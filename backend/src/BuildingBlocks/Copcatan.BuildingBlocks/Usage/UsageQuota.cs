using Copcatan.BuildingBlocks.Entitlements;

namespace Copcatan.BuildingBlocks.Usage;

public enum UsageKind
{
    Analysis,

    /// <summary>Ton düzeltme: kotada analizden daha düşük ağırlıkla sayılır (§4.7).</summary>
    Refine,
}

public enum QuotaDenial
{
    None,

    /// <summary>Günlük adil kullanım limiti (§5).</summary>
    Daily,

    /// <summary>Planın dönem havuzu (ADR-035).</summary>
    Plan,
}

/// <summary>
/// Ayrılmış kota; çağrı başarısız olursa iade edilir (kullanıcı başarısız üretim için ödemez).
/// Günlük (Redis) ve plan havuzu (SQL) parçaları ayrı tutulur, ikisi birlikte iade edilir.
/// </summary>
public sealed record QuotaReservation(
    bool Allowed,
    QuotaDenial Denial,
    TimeSpan RetryAfter,
    string DailyKey,
    int DailyUnits,
    string? PoolId,
    int PoolUnits)
{
    public static QuotaReservation Unlimited { get; } = new(true, QuotaDenial.None, TimeSpan.Zero, string.Empty, 0, null, 0);

    public static QuotaReservation Denied(QuotaDenial denial, TimeSpan retryAfter) => new(false, denial, retryAfter, string.Empty, 0, null, 0);
}

/// <summary>Adil kullanım limiti + plan havuzu. Dakikalık sınır rate limit politikasıdır. Uygulama: Usage modülü.</summary>
public interface IUsageQuota
{
    Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, Entitlement entitlement, CancellationToken cancellationToken);

    Task RefundAsync(QuotaReservation reservation, CancellationToken cancellationToken);

    /// <summary>Plan havuzunda kullanılan birim (analiz = <see cref="UsageQuotaOptions.RefinesPerAnalysis"/> birim).</summary>
    Task<int> GetPoolUnitsAsync(string poolId, CancellationToken cancellationToken);
}

public sealed class UsageQuotaOptions
{
    public const string SectionName = "Usage";

    /// <summary>Günlük adil kullanım tavanı; plan havuzundan bağımsız, kötüye kullanıma karşı (ADR-035).</summary>
    public int DailyAnalysisLimit { get; set; } = 150;

    /// <summary>Bir analiz kaç ton düzeltmeye eşit (ağırlık 1/N). Hem günlük hem plan havuzunda geçerli.</summary>
    public int RefinesPerAnalysis { get; set; } = 4;

    /// <summary>Kalan analiz: kullanılan birim yukarı yuvarlanır (yarım analiz hakkı gösterilmez).</summary>
    public int RemainingAnalyses(int limit, int usedUnits) =>
        Math.Max(0, limit - (int)Math.Ceiling(usedUnits / (double)RefinesPerAnalysis));
}
