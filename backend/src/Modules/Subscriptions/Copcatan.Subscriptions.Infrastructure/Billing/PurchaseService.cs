using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

public enum PurchaseStatus
{
    Credited,
    AlreadyCredited,
    Pending,
    Invalid,
    UnknownProduct,
    AccountMismatch,
    OwnedByOther,
    Unavailable,
}

/// <summary>
/// Tüketilebilir paket doğrulama, kredilendirme, consume ve iade (ADR-038). Durum her zaman Play Developer API'den
/// okunur; istemciye ve RTDN gövdesine güvenilmez. Aynı token iki kez kredi vermez (özet tekil + defter referansı tekil).
/// </summary>
internal sealed partial class PurchaseService(
    SubscriptionsDbContext db,
    IPlayDeveloperApi play,
    CreditWallet wallet,
    IFieldEncryptor encryptor,
    IAuditLog audit,
    IOptionsMonitor<CreditOptions> options,
    TimeProvider time,
    ILogger<PurchaseService> logger)
{
    public async Task<PurchaseStatus> VerifyAsync(Guid userId, string? productId, string? purchaseToken, CancellationToken cancellationToken)
    {
        var o = options.CurrentValue;
        if (!PurchaseTokens.IsWellFormed(purchaseToken) || string.IsNullOrEmpty(productId))
        {
            return await RejectAsync(userId, PurchaseStatus.Invalid, cancellationToken).ConfigureAwait(false);
        }

        if (!o.Packages.TryGetValue(productId, out var packageCredits))
        {
            return await RejectAsync(userId, PurchaseStatus.UnknownProduct, cancellationToken).ConfigureAwait(false);
        }

        var token = purchaseToken!;
        var hash = PurchaseTokens.Hash(token);
        var existing = await db.CreditPurchases.FirstOrDefaultAsync(p => p.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            if (existing.UserId != userId)
            {
                return await RejectAsync(userId, PurchaseStatus.OwnedByOther, cancellationToken).ConfigureAwait(false);
            }

            await TryConsumeAsync(existing, token, cancellationToken).ConfigureAwait(false);
            return PurchaseStatus.AlreadyCredited;
        }

        PlayProductPurchase? purchase;
        try
        {
            purchase = await play.GetProductAsync(productId, token, cancellationToken).ConfigureAwait(false);
        }
        catch (PlayApiUnavailableException)
        {
            return PurchaseStatus.Unavailable;
        }

        var status = purchase switch
        {
            null or { State: PlayProductState.Canceled or PlayProductState.Unknown } or { Consumed: true } => PurchaseStatus.Invalid,
            { State: PlayProductState.Pending } => PurchaseStatus.Pending,
            { ObfuscatedAccountId: { Length: > 0 } account } when !string.Equals(account, PurchaseTokens.AccountId(userId), StringComparison.Ordinal)
                => PurchaseStatus.AccountMismatch,
            _ => PurchaseStatus.Credited,
        };
        if (status != PurchaseStatus.Credited)
        {
            return await RejectAsync(userId, status, cancellationToken).ConfigureAwait(false);
        }

        var credits = packageCredits * purchase!.Quantity;
        var now = time.GetUtcNow();
        var encrypted = encryptor.Protect(token, PurchaseTokens.Purpose);
        var record = CreditPurchase.Credit(userId, productId, hash, encrypted.Ciphertext, encrypted.KeyVersion, credits, purchase.PurchaseTime ?? now);
        db.CreditPurchases.Add(record);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Aynı token için eşzamanlı doğrulama: kaydı diğer istek açtı.
            db.ChangeTracker.Clear();
            var owner = await db.CreditPurchases.AsNoTracking().Where(p => p.PurchaseTokenHash == hash).Select(p => p.UserId)
                .FirstAsync(cancellationToken).ConfigureAwait(false);
            return owner == userId
                ? PurchaseStatus.AlreadyCredited
                : await RejectAsync(userId, PurchaseStatus.OwnedByOther, cancellationToken).ConfigureAwait(false);
        }

        await wallet.ApplyAsync(userId, CreditEntryKind.Purchase, credits, Reference("purchase", hash), cancellationToken).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.CreditsPurchased, AuditOutcome.Success, userId, Reason: productId), cancellationToken)
            .ConfigureAwait(false);
        await TryConsumeAsync(record, token, cancellationToken).ConfigureAwait(false);
        return PurchaseStatus.Credited;
    }

    /// <summary>Play iadesi / voided (RTDN): defterde ters kayıt. Kayıt yoksa (hiç kredilenmedi) yapılacak bir şey yok.</summary>
    /// <summary>
    /// İade: token özetine göre (outbox yükü ham token taşımaz, ADR-057). Yeniden denemede tamamlanır: kayıt önceki denemede
    /// iade işaretlendi ama defter yazılamadıysa defter (referans tekil) ve kara liste yine uygulanır; ikinci kez düşmez.
    /// </summary>
    public async Task<bool> VoidByHashAsync(byte[] hash, CancellationToken cancellationToken)
    {
        var record = await db.CreditPurchases.FirstOrDefaultAsync(p => p.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return false;
        }

        var newlyVoided = record.MarkVoided(time.GetUtcNow());
        if (newlyVoided)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var applied = await wallet.ApplyAsync(record.UserId, CreditEntryKind.Void, record.Credits, Reference("void", hash), cancellationToken)
            .ConfigureAwait(false);
        if (!newlyVoided && !applied)
        {
            return false;
        }

        await wallet.BlockAfterVoidAsync(record.UserId, cancellationToken).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.CreditsVoided, AuditOutcome.Success, record.UserId, Reason: record.ProductId), cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    /// <summary>Consume edilemeyen satın alımları yeniden dener (arka plan işi). Bozuk tek kayıt turu durdurmaz.</summary>
    public async Task<int> ConsumePendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        var pending = await db.CreditPurchases.Where(p => p.State == CreditPurchaseState.Credited)
            .OrderBy(p => p.PurchasedAt).Take(batchSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        var done = 0;
        foreach (var record in pending)
        {
            string token;
            try
            {
                token = encryptor.Decrypt(record.PurchaseTokenCiphertext, record.PurchaseTokenKeyVersion, PurchaseTokens.Purpose);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                LogUndecryptable(logger);
                continue;
            }

            if (await TryConsumeAsync(record, token, cancellationToken).ConfigureAwait(false))
            {
                done++;
            }
        }

        return done;
    }

    internal static string Reference(string prefix, byte[] hash) => $"{prefix}:{Convert.ToHexStringLower(hash)}";

    private async Task<bool> TryConsumeAsync(CreditPurchase record, string token, CancellationToken cancellationToken)
    {
        if (record.State != CreditPurchaseState.Credited)
        {
            return false;
        }

        try
        {
            var consumed = await play.ConsumeAsync(record.ProductId, token, cancellationToken).ConfigureAwait(false)
                || (await play.GetProductAsync(record.ProductId, token, cancellationToken).ConfigureAwait(false))?.Consumed == true;
            if (!consumed)
            {
                return false;
            }
        }
        catch (PlayApiUnavailableException)
        {
            LogConsumeDeferred(logger);
            return false;
        }

        record.MarkConsumed(time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<PurchaseStatus> RejectAsync(Guid userId, PurchaseStatus status, CancellationToken cancellationToken)
    {
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.CreditsPurchaseRejected, AuditOutcome.Failure, userId, Reason: status switch
        {
            PurchaseStatus.AccountMismatch => "account_mismatch",
            PurchaseStatus.OwnedByOther => "owned_by_other",
            PurchaseStatus.UnknownProduct => "unknown_product",
            PurchaseStatus.Pending => "pending",
            _ => "invalid",
        }), cancellationToken).ConfigureAwait(false);
        return status;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Consume ertelendi (Play Developer API'ye ulaşılamadı); arka plan işi yeniden dener")]
    private static partial void LogConsumeDeferred(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Consume: satın alma token'ı çözülemedi; kayıt atlandı")]
    private static partial void LogUndecryptable(ILogger logger);
}
