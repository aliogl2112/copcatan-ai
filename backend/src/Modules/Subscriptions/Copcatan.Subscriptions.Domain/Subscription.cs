namespace Copcatan.Subscriptions.Domain;

/// <summary>
/// KULLANILMIYOR (ADR-038: abonelik yerine mesaj hakkı). Tablo silme migration'ı kullanıcı onayı bekliyor; o zamana kadar eşleme durur.
/// Kullanıcının Play aboneliği. Satın alma token'ı SHA-256 özeti (tekil arama) ve şifreli kopyası (acknowledge ve
/// yeniden senkron için, ADR-037) olarak tutulur; düz hâli saklanmaz, loglanmaz.
/// Yetki (entitlement) sunucuda bu kayıttan hesaplanır, istemciye güvenilmez (§7).
/// </summary>
public sealed class Subscription
{
    public const int HashLength = 32;
    public const int ProductIdMaxLength = 64;
    public const int CiphertextMaxLength = 4096;

    private Subscription()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string ProductId { get; private set; } = string.Empty;

    public string BasePlanId { get; private set; } = string.Empty;

    public byte[] PurchaseTokenHash { get; private set; } = [];

    /// <summary>AES-256-GCM şifreli satın alma token'ı (<c>IFieldEncryptor</c>, amaç "subscriptions.purchase_token").</summary>
    public byte[] PurchaseTokenCiphertext { get; private set; } = [];

    public int PurchaseTokenKeyVersion { get; private set; }

    public SubscriptionState State { get; private set; }

    /// <summary>Geçerli faz ücretsiz deneme mi (iptal edilmiş deneme dahil; kota deneme havuzundan düşer).</summary>
    public bool IsTrialPhase { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Kota havuzunun bağlı olduğu dönem başlangıcı (ADR-035); grace/on hold'da değişmez.</summary>
    public DateTimeOffset QuotaPeriodStart { get; private set; }

    public bool AutoRenewing { get; private set; }

    /// <summary>Play acknowledge zamanı (3 gün içinde zorunlu).</summary>
    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static Subscription Start(
        Guid userId,
        string productId,
        byte[] purchaseTokenHash,
        byte[] purchaseTokenCiphertext,
        int keyVersion,
        DateTimeOffset startedAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        ValidateId(productId, nameof(productId));
        ArgumentNullException.ThrowIfNull(purchaseTokenHash);
        ArgumentNullException.ThrowIfNull(purchaseTokenCiphertext);
        if (purchaseTokenHash.Length != HashLength)
        {
            throw new ArgumentException($"Token özeti {HashLength} bayt olmalı.", nameof(purchaseTokenHash));
        }

        if (purchaseTokenCiphertext.Length is 0 or > CiphertextMaxLength)
        {
            throw new ArgumentException("Şifreli token geçersiz.", nameof(purchaseTokenCiphertext));
        }

        return new Subscription
        {
            UserId = userId,
            ProductId = productId,
            PurchaseTokenHash = purchaseTokenHash,
            PurchaseTokenCiphertext = purchaseTokenCiphertext,
            PurchaseTokenKeyVersion = keyVersion,
            StartedAt = startedAt,
            QuotaPeriodStart = startedAt,
            ExpiresAt = startedAt,
        };
    }

    /// <summary>
    /// Play Developer API'den okunan güncel durumu uygular. Kota dönemi yalnızca deneme/aktif durumda bitiş ilerleyince
    /// (yenileme) değişir: <paramref name="periodStartForExpiry"/> ile bir plan süresi geriye, başlangıçtan önce olmamak üzere. Değişiklik varsa <c>true</c>.
    /// </summary>
    public bool Apply(
        SubscriptionState state,
        string basePlanId,
        bool isTrialPhase,
        DateTimeOffset expiresAt,
        bool autoRenewing,
        Func<DateTimeOffset, DateTimeOffset> periodStartForExpiry,
        DateTimeOffset now)
    {
        ValidateId(basePlanId, nameof(basePlanId));
        ArgumentNullException.ThrowIfNull(periodStartForExpiry);
        if (expiresAt < StartedAt)
        {
            throw new ArgumentException("Bitiş başlangıçtan önce olamaz.", nameof(expiresAt));
        }

        var isNew = UpdatedAt == default;
        var renewed = expiresAt > ExpiresAt && state is SubscriptionState.InTrial or SubscriptionState.Active;
        var changed = isNew || State != state || ExpiresAt != expiresAt || AutoRenewing != autoRenewing
            || BasePlanId != basePlanId || IsTrialPhase != isTrialPhase;
        if (isNew || renewed || IsTrialPhase != isTrialPhase)
        {
            var start = isTrialPhase ? StartedAt : periodStartForExpiry(expiresAt);
            QuotaPeriodStart = start < StartedAt ? StartedAt : start;
        }

        State = state;
        BasePlanId = basePlanId;
        IsTrialPhase = isTrialPhase;
        ExpiresAt = expiresAt;
        AutoRenewing = autoRenewing;
        UpdatedAt = now;
        return changed;
    }

    /// <summary>İade, voided veya <c>SUBSCRIPTION_REVOKED</c>: yetki hemen biter.</summary>
    public void Revoke(DateTimeOffset now)
    {
        State = SubscriptionState.Revoked;
        AutoRenewing = false;
        if (ExpiresAt > now)
        {
            ExpiresAt = now < StartedAt ? StartedAt : now;
        }

        UpdatedAt = now;
    }

    /// <summary>Plan değişikliğinde yeni token eskisini (<c>linkedPurchaseToken</c>) devralır; eski kayıt yetki vermez.</summary>
    public void Supersede(DateTimeOffset now)
    {
        State = SubscriptionState.Expired;
        AutoRenewing = false;
        if (ExpiresAt > now)
        {
            ExpiresAt = now < StartedAt ? StartedAt : now;
        }

        UpdatedAt = now;
    }

    public void MarkAcknowledged(DateTimeOffset now) => AcknowledgedAt ??= now;

    /// <summary>Premium yetkisi var mı: deneme, aktif, grace period ve iptal (süre bitene kadar).</summary>
    public bool GrantsEntitlement(DateTimeOffset now) =>
        State is SubscriptionState.InTrial or SubscriptionState.Active
            or SubscriptionState.InGracePeriod or SubscriptionState.Canceled
        && now < ExpiresAt;

    /// <summary>Havuz kimliği: abonelik + dönem başlangıcı + faz (deneme ayrı havuz).</summary>
    public string QuotaPoolId() =>
        $"{Id:N}:{QuotaPeriodStart.UtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{(IsTrialPhase ? 't' : 'p')}";

    private static void ValidateId(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        if (value.Length > ProductIdMaxLength)
        {
            throw new ArgumentException($"En fazla {ProductIdMaxLength} karakter olabilir.", paramName);
        }
    }
}
