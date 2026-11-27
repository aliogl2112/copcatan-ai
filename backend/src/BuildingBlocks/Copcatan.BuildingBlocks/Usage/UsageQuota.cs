namespace Copcatan.BuildingBlocks.Usage;

public enum UsageKind
{
    Analysis,

    /// <summary>Ton düzeltme: kotada analizden daha düşük ağırlıkla sayılır (§4.7).</summary>
    Refine,
}

/// <summary>Ayrılmış kota; çağrı başarısız olursa iade edilir (kullanıcı başarısız üretim için ödemez).</summary>
public sealed record QuotaReservation(bool Allowed, string Key, int Units, TimeSpan RetryAfter)
{
    public static QuotaReservation Unlimited { get; } = new(true, string.Empty, 0, TimeSpan.Zero);
}

/// <summary>Adil kullanım limiti (§5: varsayılan 150 analiz/gün; dakikalık sınır rate limit politikasıdır). Uygulama: Usage modülü.</summary>
public interface IUsageQuota
{
    Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, CancellationToken cancellationToken);

    Task RefundAsync(QuotaReservation reservation, CancellationToken cancellationToken);
}

public sealed class UsageQuotaOptions
{
    public const string SectionName = "Usage";

    public int DailyAnalysisLimit { get; set; } = 150;

    /// <summary>Bir analiz kaç ton düzeltmeye eşit (ağırlık 1/N).</summary>
    public int RefinesPerAnalysis { get; set; } = 4;
}
