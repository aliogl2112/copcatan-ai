using System.Security.Cryptography;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Domain;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Copcatan.Identity.Infrastructure.Auth;

/// <summary><c>DeviceSignal</c>: Android ID (dolandırıcılık önleme, ADR-038); yeniden kurulumda değişmez. Yoksa kurulum kimliği kullanılır.</summary>
public sealed record GoogleSignInRequest(string? IdToken, bool AdultConfirmed, string? TermsVersion, string? DeviceSignal = null);

/// <summary>Başarılıysa token'lar; değilse HTTP durum kodu ve sabit hata kodu.</summary>
public sealed record AuthOutcome(IssuedTokens? Tokens, Guid UserId, bool IsNewUser, int Status, string? Error)
{
    public static AuthOutcome Fail(int status, string error) => new(null, Guid.Empty, false, status, error);
}

/// <summary>
/// Giriş, yaş kapısı ve token rotasyonu (§4.6, §7). Token, e-posta ve cihaz kimliği loglanmaz/denetime yazılmaz;
/// denetimde yalnızca iç kimlikler ve sabit neden kodları vardır.
/// </summary>
internal sealed partial class AuthService(
    IdentityDbContext db,
    IGoogleIdTokenValidator google,
    AuthNonceStore nonces,
    TokenIssuer issuer,
    IFieldEncryptor encryptor,
    IAuditLog audit,
    ICreditWallet credits,
    ILogger<AuthService> logger,
    TimeProvider time)
{
    public async Task<AuthOutcome> SignInWithGoogleAsync(GoogleSignInRequest request, string deviceIdentifier, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.IdToken) || !User.IsValidTermsVersion(request.TermsVersion))
        {
            return AuthOutcome.Fail(StatusCodes.Status400BadRequest, AuthErrors.InvalidRequest);
        }

        var identity = await google.ValidateAsync(request.IdToken, ct).ConfigureAwait(false);
        if (identity is null)
        {
            return await LoginFailedAsync(StatusCodes.Status401Unauthorized, AuthErrors.InvalidIdToken, null, ct).ConfigureAwait(false);
        }

        if (identity.Nonce is null || !await nonces.TryConsumeAsync(identity.Nonce, ct).ConfigureAwait(false))
        {
            return await LoginFailedAsync(StatusCodes.Status401Unauthorized, AuthErrors.InvalidNonce, null, ct).ConfigureAwait(false);
        }

        var now = time.GetUtcNow();
        var deviceIndex = encryptor.BlindIndex(deviceIdentifier, IdentityCryptoPurposes.DeviceIdentifier);
        var subjectIndex = encryptor.BlindIndex(identity.Subject, IdentityCryptoPurposes.GoogleSubject);
        if (!request.AdultConfirmed || await IsAgeLockedAsync(deviceIndex, subjectIndex, ct).ConfigureAwait(false))
        {
            // 18 altı: hesap oluşturulmaz; cihaz ve Google hesabı kilitlenir (§4.6).
            await LockAsync([(AgeGateLockKind.Device, deviceIndex), (AgeGateLockKind.GoogleAccount, subjectIndex)], now, ct).ConfigureAwait(false);
            await audit.WriteAsync(new AuditEvent(AuditEventTypes.AgeGateDenied, AuditOutcome.Failure, Reason: AuthErrors.AgeRestricted), ct).ConfigureAwait(false);
            return AuthOutcome.Fail(StatusCodes.Status403Forbidden, AuthErrors.AgeRestricted);
        }

        // Aynı yeni kullanıcı için eşzamanlı iki giriş benzersiz indekse takılabilir: bir kez yeniden dene.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await PersistSignInAsync(identity, request.TermsVersion!, deviceIdentifier, deviceIndex, SignalOrFallback(request.DeviceSignal, deviceIdentifier), IsDeviceSignal(request.DeviceSignal), now, ct).ConfigureAwait(false);
            }
            catch (DbUpdateException) when (attempt == 1)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>İstemcideki yaş kapısında 18 altı: cihaz kilitlenir (Google hesabı henüz bilinmiyor).</summary>
    public async Task DenyAgeGateAsync(string deviceIdentifier, CancellationToken ct)
    {
        var deviceIndex = encryptor.BlindIndex(deviceIdentifier, IdentityCryptoPurposes.DeviceIdentifier);
        await LockAsync([(AgeGateLockKind.Device, deviceIndex)], time.GetUtcNow(), ct).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.AgeGateDenied, AuditOutcome.Failure, Reason: AuthErrors.AgeRestricted), ct).ConfigureAwait(false);
    }

    public async Task<AuthOutcome> RefreshAsync(string? refreshToken, string deviceIdentifier, CancellationToken ct)
    {
        if (!TokenIssuer.TryHashRefreshToken(refreshToken, out var hash))
        {
            return AuthOutcome.Fail(StatusCodes.Status401Unauthorized, AuthErrors.InvalidRefreshToken);
        }

        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct).ConfigureAwait(false);
        if (token is null)
        {
            return await RefreshFailedAsync(AuditEventTypes.RefreshFailed, "unknown_token", null, null, ct).ConfigureAwait(false);
        }

        var now = time.GetUtcNow();
        var device = await db.Devices.SingleAsync(d => d.Id == token.DeviceId, ct).ConfigureAwait(false);
        var deviceIndex = encryptor.BlindIndex(deviceIdentifier, IdentityCryptoPurposes.DeviceIdentifier);
        if (!CryptographicOperations.FixedTimeEquals(device.IdentifierBlindIndex, deviceIndex))
        {
            // Token başka cihaza taşınmış: çalınma varsayılır, aile iptal.
            await RevokeFamilyAsync(token.FamilyId, now, ct).ConfigureAwait(false);
            return await RefreshFailedAsync(AuditEventTypes.RefreshFailed, "device_mismatch", token.UserId, token.DeviceId, ct).ConfigureAwait(false);
        }

        if (token.ConsumedAt is not null && token.RevokedAt is null)
        {
            await RevokeFamilyAsync(token.FamilyId, now, ct).ConfigureAwait(false);
            return await RefreshFailedAsync(AuditEventTypes.RefreshReuseDetected, "reuse", token.UserId, token.DeviceId, ct).ConfigureAwait(false);
        }

        if (!token.IsActive(now) || device.RevokedAt is not null)
        {
            return await RefreshFailedAsync(AuditEventTypes.RefreshFailed, "inactive", token.UserId, token.DeviceId, ct).ConfigureAwait(false);
        }

        // Atomik tüketim: eşzamanlı iki rotasyondan yalnızca biri kazanır, diğeri yeniden kullanım sayılır.
        var consumed = await db.RefreshTokens
            .Where(t => t.Id == token.Id && t.ConsumedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, (DateTimeOffset?)now), ct)
            .ConfigureAwait(false);
        if (consumed == 0)
        {
            await RevokeFamilyAsync(token.FamilyId, now, ct).ConfigureAwait(false);
            return await RefreshFailedAsync(AuditEventTypes.RefreshReuseDetected, "reuse", token.UserId, token.DeviceId, ct).ConfigureAwait(false);
        }

        var user = await db.Users.SingleAsync(u => u.Id == token.UserId, ct).ConfigureAwait(false);
        if (user.DeletionRequestedAt is not null)
        {
            return await RefreshFailedAsync(AuditEventTypes.RefreshFailed, AuthErrors.AccountDeletionPending, user.Id, device.Id, ct).ConfigureAwait(false);
        }

        device.Touch(now);
        var (tokens, entity) = issuer.Issue(user.Id, device.Id, token.FamilyId, now);
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new AuthOutcome(tokens, user.Id, false, StatusCodes.Status200OK, null);
    }

    public async Task LogoutAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.DeviceId == deviceId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct)
            .ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.Logout, AuditOutcome.Success, userId, deviceId), ct).ConfigureAwait(false);
    }

    /// <summary>Hesap silme talebi (§8): tüm oturumlar kapanır; kalıcı silme işi 30 gün içinde çalışır.</summary>
    public async Task<bool> RequestDeletionAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct).ConfigureAwait(false);
        if (user is null)
        {
            return false;
        }

        var now = time.GetUtcNow();
        user.RequestDeletion(now);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct)
            .ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.AccountDeletionRequested, AuditOutcome.Success, userId, deviceId), ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Sahiplik kontrolü: cihaz bu kullanıcıya ait değilse bulunamadı sayılır (IDOR yok).</summary>
    public async Task<bool> RevokeDeviceAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var device = await db.Devices.SingleOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId && d.RevokedAt == null, ct).ConfigureAwait(false);
        if (device is null)
        {
            return false;
        }

        var now = time.GetUtcNow();
        device.Revoke(now);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await db.RefreshTokens
            .Where(t => t.DeviceId == deviceId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct)
            .ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.DeviceRevoked, AuditOutcome.Success, userId, deviceId), ct).ConfigureAwait(false);
        return true;
    }

    private async Task<AuthOutcome> PersistSignInAsync(
        GoogleIdentity identity, string termsVersion, string deviceIdentifier, byte[] deviceIndex, string deviceSignal, bool hasDeviceSignal, DateTimeOffset now, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.GoogleSubject == identity.Subject, ct).ConfigureAwait(false);
        var isNew = user is null;
        if (user is null)
        {
            user = User.Register(identity.Subject, now);
            db.Users.Add(user);
        }
        else if (user.DeletionRequestedAt is not null)
        {
            return await LoginFailedAsync(StatusCodes.Status403Forbidden, AuthErrors.AccountDeletionPending, user.Id, ct).ConfigureAwait(false);
        }

        user.ConfirmAdult(now);
        user.AcceptTerms(termsVersion, now);
        if (identity.Email is { } email)
        {
            UpdateEmail(user, email.Trim());
        }

        var device = isNew
            ? null
            : await db.Devices.SingleOrDefaultAsync(d => d.UserId == user.Id && d.IdentifierBlindIndex == deviceIndex, ct).ConfigureAwait(false);
        if (device is null)
        {
            var protectedId = encryptor.Protect(deviceIdentifier, IdentityCryptoPurposes.DeviceIdentifier);
            device = Device.Register(user.Id, protectedId.Ciphertext, protectedId.BlindIndex, protectedId.KeyVersion, now);
            db.Devices.Add(device);
        }
        else
        {
            device.Reactivate(now);
        }

        var (tokens, entity) = issuer.Issue(user.Id, device.Id, Guid.NewGuid(), now);
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.LoginSucceeded, AuditOutcome.Success, user.Id, device.Id), ct).ConfigureAwait(false);
        await CreditsOnSignInAsync(user.Id, isNew, identity.Subject, deviceSignal, hasDeviceSignal, ct).ConfigureAwait(false);
        return new AuthOutcome(tokens, user.Id, isNew, StatusCodes.Status200OK, null);
    }

    private void UpdateEmail(User user, string email)
    {
        // Blind index büyük harfe normalize edilmiş değer üzerinden: aynı adres farklı yazımla eşleşir.
        var index = encryptor.BlindIndex(email.ToUpperInvariant(), IdentityCryptoPurposes.Email);
        if (user.EmailBlindIndex is not null && CryptographicOperations.FixedTimeEquals(user.EmailBlindIndex, index))
        {
            return;
        }

        var encrypted = encryptor.Protect(email, IdentityCryptoPurposes.Email);
        user.SetEncryptedEmail(encrypted.Ciphertext, index, encrypted.KeyVersion);
    }

    private async Task<bool> IsAgeLockedAsync(byte[] deviceIndex, byte[] subjectIndex, CancellationToken ct) =>
        await db.AgeGateLocks.AnyAsync(
            l => (l.Kind == AgeGateLockKind.Device && l.BlindIndex == deviceIndex)
                || (l.Kind == AgeGateLockKind.GoogleAccount && l.BlindIndex == subjectIndex),
            ct).ConfigureAwait(false);

    private async Task LockAsync(IReadOnlyList<(AgeGateLockKind Kind, byte[] Index)> locks, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var (kind, index) in locks)
        {
            if (!await db.AgeGateLocks.AnyAsync(l => l.Kind == kind && l.BlindIndex == index, ct).ConfigureAwait(false))
            {
                db.AgeGateLocks.Add(AgeGateLock.Create(kind, index, now));
            }
        }

        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Eşzamanlı istek aynı kilidi yazdı: sonuç aynı (kilitli).
            db.ChangeTracker.Clear();
        }
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct)
            .ConfigureAwait(false);

    private async Task<AuthOutcome> LoginFailedAsync(int status, string error, Guid? userId, CancellationToken ct)
    {
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.LoginFailed, AuditOutcome.Failure, userId, Reason: error), ct).ConfigureAwait(false);
        return AuthOutcome.Fail(status, error);
    }

    private async Task<AuthOutcome> RefreshFailedAsync(string eventType, string reason, Guid? userId, Guid? deviceId, CancellationToken ct)
    {
        await audit.WriteAsync(new AuditEvent(eventType, AuditOutcome.Failure, userId, deviceId, reason), ct).ConfigureAwait(false);
        return AuthOutcome.Fail(StatusCodes.Status401Unauthorized, AuthErrors.InvalidRefreshToken);
    }

    internal const int MaxDeviceSignalLength = 128;

    /// <summary>Android ID biçimi (16 hex) veya makul uzunlukta yazdırılabilir değer; aksi hâlde kurulum kimliği.</summary>
    internal static string SignalOrFallback(string? signal, string deviceIdentifier) => IsDeviceSignal(signal) ? signal! : deviceIdentifier;

    internal static bool IsDeviceSignal(string? signal) =>
        signal is { Length: > 0 and <= MaxDeviceSignalLength } && signal.All(c => c is > ' ' and < (char)127);

    /// <summary>Hak hesabı: cihaz bağlama, hoş geldin hakkı veya kara liste borcu (ADR-038); idempotent. Hata girişi engellemez.</summary>
    private async Task CreditsOnSignInAsync(Guid userId, bool isNew, string subject, string deviceSignal, bool hasDeviceSignal, CancellationToken ct)
    {
        try
        {
            await credits.OnSignInAsync(userId, isNew, subject, deviceSignal, hasDeviceSignal, ct).ConfigureAwait(false);
        }
        catch (DbUpdateException ex)
        {
            LogWelcomeFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hoş geldin hakkı verilemedi; sonraki girişte yeniden denenecek")]
    private static partial void LogWelcomeFailed(ILogger logger, Exception exception);
}
