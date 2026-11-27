namespace Copcatan.Subscriptions.Application;

/// <summary>Play <c>subscriptionsv2</c> <c>subscriptionState</c> değerleri (kendi enum'umuz; SDK türü dışarı sızmaz).</summary>
public enum PlaySubscriptionState
{
    Unspecified,
    Pending,
    Active,
    Paused,
    InGracePeriod,
    OnHold,
    Canceled,
    Expired,
    PendingPurchaseCanceled,
}

/// <summary>
/// <c>purchases.subscriptionsv2.get</c> sonucunun ihtiyaç duyulan alanları. Tek ürün olduğundan ilk satır kalemi kullanılır.
/// </summary>
public sealed record PlaySubscription(
    PlaySubscriptionState State,
    string? ProductId,
    string? BasePlanId,
    DateTimeOffset? StartTime,
    DateTimeOffset? ExpiryTime,
    bool AutoRenewing,
    bool IsFreeTrial,
    bool Acknowledged,
    string? LinkedPurchaseToken,
    string? ObfuscatedAccountId,
    bool TestPurchase);

/// <summary>Play Developer API'ye geçici olarak ulaşılamıyor (5xx, zaman aşımı, kimlik bilgisi yok): istemci/RTDN yeniden dener.</summary>
public sealed class PlayApiUnavailableException : Exception
{
    public PlayApiUnavailableException()
    {
    }

    public PlayApiUnavailableException(string message)
        : base(message)
    {
    }

    public PlayApiUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Google Play Developer API (ADR-037). Testlerde sahte uygulama ile değiştirilir; uygulamada bypass yoktur.</summary>
public interface IPlayDeveloperApi
{
    /// <summary>Token geçersiz/bilinmiyorsa <c>null</c>; geçici hatada <see cref="PlayApiUnavailableException"/>.</summary>
    Task<PlaySubscription?> GetSubscriptionAsync(string purchaseToken, CancellationToken cancellationToken);

    /// <summary><c>purchases.subscriptions.acknowledge</c>; kalıcı rette (ör. zaten onaylı) <c>false</c>, geçici hatada <see cref="PlayApiUnavailableException"/>.</summary>
    Task<bool> AcknowledgeAsync(string productId, string purchaseToken, CancellationToken cancellationToken);
}
