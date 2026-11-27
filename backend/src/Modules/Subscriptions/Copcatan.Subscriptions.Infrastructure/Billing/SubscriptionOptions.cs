namespace Copcatan.Subscriptions.Infrastructure.Billing;

public enum PlanPeriod
{
    Week = 1,
    Month = 2,
    Year = 3,
}

/// <summary>Base plan kotası (ADR-035). Fiyat burada yok: fiyat yalnızca Play Console'da tanımlanır.</summary>
public sealed class PlanOptions
{
    /// <summary>Faturalama dönemi başına analiz havuzu.</summary>
    public int AnalysisLimit { get; set; }

    public PlanPeriod Period { get; set; }
}

public sealed class TrialOptions
{
    /// <summary>Ücretsiz deneme boyunca toplam analiz.</summary>
    public int AnalysisLimit { get; set; }

    public int Days { get; set; }
}

/// <summary>RTDN Pub/Sub push aboneliğinin OIDC kimliği (ADR-037).</summary>
public sealed class RtdnOptions
{
    /// <summary>Push aboneliğinde tanımlı <c>audience</c> (genelde uç URL'si).</summary>
    public string? Audience { get; set; }

    /// <summary>Push isteğini imzalayan servis hesabı e-postası.</summary>
    public string? ServiceAccountEmail { get; set; }
}

/// <summary>
/// <c>Subscriptions</c> yapılandırması. Plan kotaları ve deneme limiti burada; koda sabit değer yazılmaz,
/// varsayılanlar <c>appsettings.json</c>'dadır (weekly 40, monthly 150, yearly 1.100, deneme 7 gün / 15 analiz).
/// </summary>
public sealed class SubscriptionOptions
{
    public const string SectionName = "Subscriptions";

    public string PackageName { get; set; } = string.Empty;

    /// <summary>Tek abonelik ürünü (§7: <c>cop_premium</c>).</summary>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>Anahtar Play base plan kimliği (ör. <c>weekly</c>). Tanımsız base plan satın alımı reddedilir.</summary>
    public Dictionary<string, PlanOptions> Plans { get; } = new(StringComparer.Ordinal);

    public TrialOptions Trial { get; } = new();

    public RtdnOptions Rtdn { get; } = new();

    /// <summary>Play Developer API servis hesabı JSON'u (Key Vault). Boşsa Application Default Credentials.</summary>
    public string? ServiceAccountJson { get; set; }

    /// <summary>Acknowledge yeniden deneme aralığı (Play 3 gün içinde ister).</summary>
    public TimeSpan AcknowledgeRetryInterval { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>RTDN kimliği eksikse uygulama açılır ama her push reddedilir (kapalı başarısız).</summary>
    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(PackageName)
        && !string.IsNullOrWhiteSpace(ProductId)
        && Plans.Count > 0
        && Plans.All(p => p.Key.Length is > 0 and <= 64 && p.Value.AnalysisLimit > 0 && Enum.IsDefined(p.Value.Period))
        && Trial.AnalysisLimit > 0
        && Trial.Days is > 0 and <= 31
        && AcknowledgeRetryInterval > TimeSpan.Zero;
}

public static class PlanPeriods
{
    public static DateTimeOffset Add(DateTimeOffset value, PlanPeriod period, int count) => period switch
    {
        PlanPeriod.Week => value.AddDays(7 * count),
        PlanPeriod.Month => value.AddMonths(count),
        PlanPeriod.Year => value.AddYears(count),
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}
