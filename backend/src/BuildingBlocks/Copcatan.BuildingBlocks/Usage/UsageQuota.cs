namespace Copcatan.BuildingBlocks.Usage;

public enum UsageKind
{
    Analysis,

    /// <summary>Ton düzeltme: günlük sayaçta analizden daha düşük ağırlıkla sayılır (§4.7).</summary>
    Refine,
}

/// <summary>Ayrılmış günlük kota; çağrı başarısız olursa iade edilir.</summary>
public sealed record QuotaReservation(bool Allowed, string Key, int Units, TimeSpan RetryAfter)
{
    public static QuotaReservation Unlimited { get; } = new(true, string.Empty, 0, TimeSpan.Zero);
}

/// <summary>
/// Günlük üretim sayacı (ADR-038): yalnızca satın almadan sonraki iade penceresinde sınır uygulanır; dışında sınır yok, sayaç
/// yalnızca yüksek kullanım alarmı içindir. Dakikalık sınır rate limit politikasıdır. Uygulama: Usage modülü.
/// </summary>
public interface IUsageQuota
{
    /// <summary>Günlük sayaca ekler; <c>dailyAnalysisLimit</c> günlük analiz eşdeğeri sınırdır, <c>null</c> sınırsız.</summary>
    Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, int? dailyAnalysisLimit, CancellationToken cancellationToken);

    Task RefundAsync(QuotaReservation reservation, CancellationToken cancellationToken);
}

public sealed class UsageQuotaOptions
{
    public const string SectionName = "Usage";

    /// <summary>Bir analiz kaç ton düzeltmeye eşit (ağırlık 1/N).</summary>
    public int RefinesPerAnalysis { get; set; } = 4;

    /// <summary>Günlük analiz eşdeğeri bu sayıyı geçince bir kez uyarı loglanır (engellemez); 0 kapalı.</summary>
    public int AlertDailyAnalyses { get; set; } = 1000;
}
