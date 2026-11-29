using Copcatan.BuildingBlocks.Accounts;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Identity.Infrastructure.Export;

public sealed record IdentityExport(
    Guid UserId,
    string GoogleSubject,
    string? Email,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AdultConfirmedAt,
    string? TermsVersion,
    DateTimeOffset? TermsAcceptedAt,
    DateTimeOffset? DeletionRequestedAt,
    IdentityPreferencesExport Preferences,
    IReadOnlyList<IdentityDeviceExport> Devices);

public sealed record IdentityPreferencesExport(string? Language, string? Theme, bool DetectMessageLanguage, DateTimeOffset? UpdatedAt, DateTimeOffset? TourCompletedAt);

public sealed record IdentityDeviceExport(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, DateTimeOffset? RevokedAt);

/// <summary>
/// Profil, tercihler ve cihaz kayıtları (ADR-050). E-posta çözülmüş verilir; refresh token özetleri, blind index'ler ve
/// ham cihaz tanımlayıcısı (oturumu cihaza bağlayan değer) verilmez. Yaş kilidi kayıtları kimliğe değil özetle tutulur.
/// </summary>
internal sealed class IdentityExporter(IdentityDbContext db, IFieldEncryptor encryptor) : IAccountDataExporter
{
    public string Section => "identity";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, cancellationToken).ConfigureAwait(false);
        var devices = await db.Devices.AsNoTracking().Where(d => d.UserId == userId)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new IdentityDeviceExport(d.Id, d.CreatedAt, d.LastSeenAt, d.RevokedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var email = user.EmailCiphertext is { } cipher && user.EmailKeyVersion is { } version
            ? encryptor.Decrypt(cipher, version, IdentityCryptoPurposes.Email)
            : null;

        return new IdentityExport(
            user.Id,
            user.GoogleSubject,
            email,
            user.CreatedAt,
            user.AdultConfirmedAt,
            user.TermsVersion,
            user.TermsAcceptedAt,
            user.DeletionRequestedAt,
            new IdentityPreferencesExport(user.PreferredLanguage, user.ThemePreference, user.DetectMessageLanguage, user.PreferencesUpdatedAt, user.TourCompletedAt),
            devices);
    }
}
