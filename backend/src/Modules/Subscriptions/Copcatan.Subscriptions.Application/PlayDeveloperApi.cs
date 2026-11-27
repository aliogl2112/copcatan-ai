namespace Copcatan.Subscriptions.Application;

/// <summary>Play tek seferlik ürün <c>purchaseState</c>.</summary>
public enum PlayProductState
{
    Purchased,
    Canceled,
    Pending,
    Unknown,
}

/// <summary><c>purchases.products.get</c> sonucunun ihtiyaç duyulan alanları (SDK türü dışarı sızmaz).</summary>
public sealed record PlayProductPurchase(
    PlayProductState State,
    bool Consumed,
    int Quantity,
    string? ObfuscatedAccountId,
    DateTimeOffset? PurchaseTime,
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

/// <summary>Google Play Developer API, tüketilebilir ürünler (ADR-038). Testlerde sahte uygulama; uygulamada bypass yoktur.</summary>
public interface IPlayDeveloperApi
{
    /// <summary>Token/ürün geçersizse <c>null</c>; geçici hatada <see cref="PlayApiUnavailableException"/>.</summary>
    Task<PlayProductPurchase?> GetProductAsync(string productId, string purchaseToken, CancellationToken cancellationToken);

    /// <summary><c>purchases.products.consume</c> (aynı paket yeniden alınabilsin); kalıcı rette <c>false</c>.</summary>
    Task<bool> ConsumeAsync(string productId, string purchaseToken, CancellationToken cancellationToken);
}
