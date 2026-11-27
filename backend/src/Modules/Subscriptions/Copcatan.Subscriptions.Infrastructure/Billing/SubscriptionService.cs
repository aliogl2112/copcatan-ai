using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

public enum VerifyStatus
{
    Ok,
    Pending,
    Invalid,
    AccountMismatch,
    OwnedByOther,
    UnknownPlan,
    Unavailable,
}

public sealed record VerifyResult(VerifyStatus Status, Subscription? Subscription = null);

public enum SyncStatus
{
    Updated,

    /// <summary>Token henüz bir kullanıcıya bağlanmadı (istemci doğrulamasından önce gelen RTDN); istemci doğrulaması kaydı açar.</summary>
    NotLinked,
    Unavailable,
}

/// <summary>
/// Satın alma doğrulama, RTDN senkronu ve acknowledge (ADR-037). Durum her zaman Play Developer API'den okunur;
/// istemci veya bildirim gövdesindeki duruma güvenilmez.
/// </summary>
public sealed partial class SubscriptionService(
    SubscriptionsDbContext db,
    IPlayDeveloperApi play,
    IFieldEncryptor encryptor,
    IAuditLog audit,
    IOptionsMonitor<SubscriptionOptions> options,
    TimeProvider time,
    ILogger<SubscriptionService> logger)
{
    /// <summary>Play acknowledge süresi.</summary>
    public static readonly TimeSpan AcknowledgeWindow = TimeSpan.FromDays(3);

    public async Task<VerifyResult> VerifyAsync(Guid userId, string? purchaseToken, CancellationToken cancellationToken)
    {
        if (!PurchaseTokens.IsWellFormed(purchaseToken))
        {
            return await RejectAsync(userId, VerifyStatus.Invalid, cancellationToken).ConfigureAwait(false);
        }

        var token = purchaseToken!;
        PlaySubscription? purchase;
        try
        {
            purchase = await play.GetSubscriptionAsync(token, cancellationToken).ConfigureAwait(false);
        }
        catch (PlayApiUnavailableException)
        {
            return new VerifyResult(VerifyStatus.Unavailable);
        }

        var o = options.CurrentValue;
        var status = Check(purchase, userId, o);
        if (status != VerifyStatus.Ok)
        {
            return await RejectAsync(userId, status, cancellationToken).ConfigureAwait(false);
        }

        var hash = PurchaseTokens.Hash(token);
        var subscription = await db.Subscriptions.FirstOrDefaultAsync(s => s.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (subscription is not null && subscription.UserId != userId)
        {
            return await RejectAsync(userId, VerifyStatus.OwnedByOther, cancellationToken).ConfigureAwait(false);
        }

        var now = time.GetUtcNow();
        if (subscription is null)
        {
            var encrypted = encryptor.Protect(token, PurchaseTokens.Purpose);
            subscription = Subscription.Start(userId, o.ProductId, hash, encrypted.Ciphertext, encrypted.KeyVersion, purchase!.StartTime ?? now);
            db.Subscriptions.Add(subscription);
        }

        Apply(subscription, purchase!, o, now);
        await SupersedeLinkedAsync(userId, purchase!.LinkedPurchaseToken, now, cancellationToken).ConfigureAwait(false);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException) when (db.Entry(subscription).State == EntityState.Added)
        {
            // Aynı token için eşzamanlı doğrulama: kaydı diğer istek açtı; sahipliğiyle birlikte yeniden oku.
            db.ChangeTracker.Clear();
            subscription = await db.Subscriptions.AsNoTracking().FirstAsync(s => s.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
            return subscription.UserId == userId
                ? new VerifyResult(VerifyStatus.Ok, subscription)
                : await RejectAsync(userId, VerifyStatus.OwnedByOther, cancellationToken).ConfigureAwait(false);
        }

        await TryAcknowledgeAsync(subscription, token, purchase!.Acknowledged, cancellationToken).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.SubscriptionVerified, AuditOutcome.Success, userId, Reason: StateCode(subscription.State)), cancellationToken)
            .ConfigureAwait(false);
        return new VerifyResult(VerifyStatus.Ok, subscription);
    }

    /// <summary>RTDN tetiklemesi: kayıt varsa güncel durumu Play'den okuyup uygular.</summary>
    public async Task<SyncStatus> SyncAsync(string purchaseToken, CancellationToken cancellationToken)
    {
        var hash = PurchaseTokens.Hash(purchaseToken);
        var subscription = await db.Subscriptions.FirstOrDefaultAsync(s => s.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return SyncStatus.NotLinked;
        }

        PlaySubscription? purchase;
        try
        {
            purchase = await play.GetSubscriptionAsync(purchaseToken, cancellationToken).ConfigureAwait(false);
        }
        catch (PlayApiUnavailableException)
        {
            return SyncStatus.Unavailable;
        }

        var o = options.CurrentValue;
        if (purchase is null || purchase.ProductId != o.ProductId || purchase.BasePlanId is null || !o.Plans.ContainsKey(purchase.BasePlanId))
        {
            // Play token'ı tanımıyor: kayıt değiştirilmez, bir sonraki bildirim veya istemci doğrulaması düzeltir.
            LogUnknownToken(logger);
            return SyncStatus.Updated;
        }

        var now = time.GetUtcNow();
        var before = subscription.State;
        Apply(subscription, purchase, o, now);
        await SupersedeLinkedAsync(subscription.UserId, purchase.LinkedPurchaseToken, now, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await TryAcknowledgeAsync(subscription, purchaseToken, purchase.Acknowledged, cancellationToken).ConfigureAwait(false);
        if (before != subscription.State)
        {
            await audit.WriteAsync(
                new AuditEvent(AuditEventTypes.SubscriptionStateChanged, AuditOutcome.Success, subscription.UserId, Reason: StateCode(subscription.State)),
                cancellationToken).ConfigureAwait(false);
        }

        return SyncStatus.Updated;
    }

    /// <summary>İade/voided veya <c>SUBSCRIPTION_REVOKED</c>: yetki hemen biter.</summary>
    public async Task<SyncStatus> RevokeAsync(string purchaseToken, CancellationToken cancellationToken)
    {
        var hash = PurchaseTokens.Hash(purchaseToken);
        var subscription = await db.Subscriptions.FirstOrDefaultAsync(s => s.PurchaseTokenHash == hash, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return SyncStatus.NotLinked;
        }

        if (subscription.State != SubscriptionState.Revoked)
        {
            subscription.Revoke(time.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await audit.WriteAsync(
                new AuditEvent(AuditEventTypes.SubscriptionStateChanged, AuditOutcome.Success, subscription.UserId, Reason: StateCode(subscription.State)),
                cancellationToken).ConfigureAwait(false);
        }

        return SyncStatus.Updated;
    }

    /// <summary>Onaylanmamış ve 3 günlük pencerede olan kayıtları yeniden dener (arka plan işi).</summary>
    public async Task<int> AcknowledgePendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        var since = time.GetUtcNow() - AcknowledgeWindow;
        var pending = await db.Subscriptions
            .Where(s => s.AcknowledgedAt == null && s.StartedAt > since
                && s.State != SubscriptionState.Expired && s.State != SubscriptionState.Revoked)
            .OrderBy(s => s.StartedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var done = 0;
        foreach (var subscription in pending)
        {
            string token;
            try
            {
                token = encryptor.Decrypt(subscription.PurchaseTokenCiphertext, subscription.PurchaseTokenKeyVersion, PurchaseTokens.Purpose);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Tek bozuk kayıt (ör. döndürülmüş anahtar) turun geri kalanını durdurmaz.
                LogUndecryptable(logger);
                continue;
            }

            if (await TryAcknowledgeAsync(subscription, token, false, cancellationToken).ConfigureAwait(false))
            {
                done++;
            }
        }

        return done;
    }

    internal static SubscriptionState MapState(PlaySubscription purchase) => purchase.State switch
    {
        PlaySubscriptionState.Active => purchase.IsFreeTrial ? SubscriptionState.InTrial : SubscriptionState.Active,
        PlaySubscriptionState.InGracePeriod => SubscriptionState.InGracePeriod,
        PlaySubscriptionState.OnHold or PlaySubscriptionState.Paused => SubscriptionState.OnHold,
        PlaySubscriptionState.Canceled => SubscriptionState.Canceled,
        _ => SubscriptionState.Expired,
    };

    public static string StateCode(SubscriptionState state) => state switch
    {
        SubscriptionState.InTrial => "trial",
        SubscriptionState.Active => "active",
        SubscriptionState.InGracePeriod => "grace",
        SubscriptionState.OnHold => "on_hold",
        SubscriptionState.Canceled => "canceled",
        SubscriptionState.Expired => "expired",
        SubscriptionState.Revoked => "revoked",
        _ => "none",
    };

    private static VerifyStatus Check(PlaySubscription? purchase, Guid userId, SubscriptionOptions o)
    {
        if (purchase is null || purchase.ProductId != o.ProductId || purchase.State == PlaySubscriptionState.Unspecified)
        {
            return VerifyStatus.Invalid;
        }

        if (purchase.State == PlaySubscriptionState.Pending)
        {
            return VerifyStatus.Pending;
        }

        // Uygulama içi satın alımda istemci obfuscatedAccountId gönderir; farklıysa token başka hesaba aittir.
        if (purchase.ObfuscatedAccountId is { Length: > 0 } accountId
            && !string.Equals(accountId, PurchaseTokens.AccountId(userId), StringComparison.Ordinal))
        {
            return VerifyStatus.AccountMismatch;
        }

        return purchase.BasePlanId is not null && o.Plans.ContainsKey(purchase.BasePlanId) ? VerifyStatus.Ok : VerifyStatus.UnknownPlan;
    }

    private static void Apply(Subscription subscription, PlaySubscription purchase, SubscriptionOptions o, DateTimeOffset now)
    {
        if (subscription.State == SubscriptionState.Revoked && subscription.UpdatedAt != default)
        {
            return; // İade/voided kesindir; Play sonradan EXPIRED döndürür.
        }

        var period = o.Plans[purchase.BasePlanId!].Period;
        var expiry = purchase.ExpiryTime ?? now;
        if (expiry < subscription.StartedAt)
        {
            expiry = subscription.StartedAt;
        }

        subscription.Apply(MapState(purchase), purchase.BasePlanId!, purchase.IsFreeTrial, expiry, purchase.AutoRenewing,
            e => PlanPeriods.Add(e, period, -1), now);
    }

    private async Task SupersedeLinkedAsync(Guid userId, string? linkedToken, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!PurchaseTokens.IsWellFormed(linkedToken))
        {
            return;
        }

        var linkedHash = PurchaseTokens.Hash(linkedToken!);
        var old = await db.Subscriptions.FirstOrDefaultAsync(s => s.PurchaseTokenHash == linkedHash && s.UserId == userId, cancellationToken)
            .ConfigureAwait(false);
        if (old is not null && old.State is not SubscriptionState.Expired and not SubscriptionState.Revoked)
        {
            old.Supersede(now);
        }
    }

    private async Task<bool> TryAcknowledgeAsync(Subscription subscription, string token, bool alreadyAcknowledged, CancellationToken cancellationToken)
    {
        if (subscription.AcknowledgedAt is not null)
        {
            return false;
        }

        var now = time.GetUtcNow();
        if (!alreadyAcknowledged)
        {
            if (subscription.State is not (SubscriptionState.InTrial or SubscriptionState.Active or SubscriptionState.InGracePeriod or SubscriptionState.Canceled))
            {
                return false;
            }

            try
            {
                alreadyAcknowledged = await play.AcknowledgeAsync(subscription.ProductId, token, cancellationToken).ConfigureAwait(false)
                    || (await play.GetSubscriptionAsync(token, cancellationToken).ConfigureAwait(false))?.Acknowledged == true;
            }
            catch (PlayApiUnavailableException)
            {
                LogAcknowledgeDeferred(logger);
                return false;
            }
        }

        if (!alreadyAcknowledged)
        {
            return false;
        }

        subscription.MarkAcknowledged(now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<VerifyResult> RejectAsync(Guid userId, VerifyStatus status, CancellationToken cancellationToken)
    {
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.SubscriptionRejected, AuditOutcome.Failure, userId, Reason: status switch
        {
            VerifyStatus.AccountMismatch => "account_mismatch",
            VerifyStatus.OwnedByOther => "owned_by_other",
            VerifyStatus.UnknownPlan => "unknown_plan",
            VerifyStatus.Pending => "pending",
            _ => "invalid",
        }), cancellationToken).ConfigureAwait(false);
        return new VerifyResult(status);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RTDN: Play token'ı tanımadı veya ürün/plan uyuşmuyor; kayıt değişmedi")]
    private static partial void LogUnknownToken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Acknowledge: satın alma token'ı çözülemedi; kayıt atlandı")]
    private static partial void LogUndecryptable(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Acknowledge ertelendi (Play Developer API'ye ulaşılamadı); arka plan işi yeniden dener")]
    private static partial void LogAcknowledgeDeferred(ILogger logger);
}
