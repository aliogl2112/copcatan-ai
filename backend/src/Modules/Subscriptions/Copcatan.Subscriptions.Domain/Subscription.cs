namespace Copcatan.Subscriptions.Domain;

/// <summary>
/// Kullanıcının Play aboneliği. Satın alma token'ının yalnızca SHA-256 özeti tutulur.
/// Yetki (entitlement) sunucuda bu kayıttan hesaplanır, istemciye güvenilmez (§7).
/// </summary>
public sealed class Subscription
{
    public const int HashLength = 32;
    public const int ProductIdMaxLength = 64;

    private Subscription()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string ProductId { get; private set; } = string.Empty;

    public string BasePlanId { get; private set; } = string.Empty;

    public byte[] PurchaseTokenHash { get; private set; } = [];

    public SubscriptionState State { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool AutoRenewing { get; private set; }

    /// <summary>Play acknowledge zamanı (3 gün içinde zorunlu).</summary>
    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static Subscription Start(
        Guid userId,
        string productId,
        string basePlanId,
        byte[] purchaseTokenHash,
        SubscriptionState state,
        DateTimeOffset startedAt,
        DateTimeOffset expiresAt,
        bool autoRenewing,
        DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        ValidateId(productId, nameof(productId));
        ValidateId(basePlanId, nameof(basePlanId));
        ArgumentNullException.ThrowIfNull(purchaseTokenHash);
        if (purchaseTokenHash.Length != HashLength)
        {
            throw new ArgumentException($"Token özeti {HashLength} bayt olmalı.", nameof(purchaseTokenHash));
        }

        var subscription = new Subscription
        {
            UserId = userId,
            ProductId = productId,
            BasePlanId = basePlanId,
            PurchaseTokenHash = purchaseTokenHash,
            StartedAt = startedAt,
        };
        subscription.Apply(state, expiresAt, autoRenewing, now);
        return subscription;
    }

    /// <summary>Play Developer API veya RTDN'den gelen güncel durumu uygular.</summary>
    public void Apply(SubscriptionState state, DateTimeOffset expiresAt, bool autoRenewing, DateTimeOffset now)
    {
        if (expiresAt < StartedAt)
        {
            throw new ArgumentException("Bitiş başlangıçtan önce olamaz.", nameof(expiresAt));
        }

        State = state;
        ExpiresAt = expiresAt;
        AutoRenewing = autoRenewing;
        UpdatedAt = now;
    }

    public void MarkAcknowledged(DateTimeOffset now) => AcknowledgedAt ??= now;

    /// <summary>Premium yetkisi var mı: deneme, aktif, grace period ve iptal (süre bitene kadar).</summary>
    public bool GrantsEntitlement(DateTimeOffset now) =>
        State is SubscriptionState.InTrial or SubscriptionState.Active
            or SubscriptionState.InGracePeriod or SubscriptionState.Canceled
        && now < ExpiresAt;

    private static void ValidateId(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        if (value.Length > ProductIdMaxLength)
        {
            throw new ArgumentException($"En fazla {ProductIdMaxLength} karakter olabilir.", paramName);
        }
    }
}
