namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>Profil analizi hak kademesi: en fazla <see cref="MaxScreens"/> ekran için <see cref="Cost"/> hak (§4.10).</summary>
public sealed class ProfileTier
{
    public int MaxScreens { get; set; }

    public int Cost { get; set; }
}

public sealed class RefundWindowOptions
{
    public int Hours { get; set; }

    /// <summary>Pencere içinde günlük analiz eşdeğeri sınır; pencere dışında sınır yok.</summary>
    public int DailyLimit { get; set; }
}

public sealed class CreditCosts
{
    public int Analyze { get; set; }

    /// <summary>Ücretsiz ton düzeltmeler bittikten sonra her ton düzeltmenin hakkı.</summary>
    public int Refine { get; set; }
}

/// <summary>RTDN Pub/Sub push aboneliğinin OIDC kimliği (ADR-037).</summary>
public sealed class RtdnOptions
{
    public string? Audience { get; set; }

    public string? ServiceAccountEmail { get; set; }
}

/// <summary>
/// <c>Credits</c> yapılandırması (ADR-038): paket hakları, maliyetler ve hoş geldin hakkı burada; koda sabit değer yazılmaz,
/// varsayılanlar <c>appsettings.json</c>'dadır. Fiyat yok: fiyat yalnızca Play Console'da.
/// </summary>
public sealed class CreditOptions
{
    public const string SectionName = "Credits";

    public string PackageName { get; set; } = string.Empty;

    public int WelcomeCredits { get; set; }

    /// <summary>Anahtar Play ürün kimliği (ör. <c>credits_50</c>), değer verdiği hak. Tanımsız ürün reddedilir.</summary>
    public Dictionary<string, int> Packages { get; } = new(StringComparer.Ordinal);

    public CreditCosts Costs { get; } = new();

    /// <summary>Analiz başına ücretsiz ton düzeltme sayısı.</summary>
    public int FreeRefinesPerAnalysis { get; set; }

    public List<ProfileTier> ProfileTiers { get; } = [];

    public RtdnOptions Rtdn { get; } = new();

    /// <summary>Play Developer API servis hesabı JSON'u (Key Vault). Boşsa Application Default Credentials.</summary>
    public string? ServiceAccountJson { get; set; }

    public TimeSpan ConsumeRetryInterval { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Satın almadan sonraki iade penceresi ve bu pencerede günlük üretim sınırı (yalnızca sunucu ayarı, ADR-038).</summary>
    public RefundWindowOptions RefundWindow { get; } = new();

    /// <summary>RTDN kimliği eksikse üretim dışında uygulama açılır ama her push reddedilir (kapalı başarısız); üretimde açılış durur.</summary>
    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(PackageName)
        && WelcomeCredits >= 0
        && Packages.Count > 0
        && Packages.All(p => p.Key.Length is > 0 and <= 64 && p.Value > 0)
        && Costs.Analyze > 0 && Costs.Refine >= 0
        && FreeRefinesPerAnalysis >= 0
        && ProfileTiers.Count > 0
        && ProfileTiers.All(t => t.MaxScreens > 0 && t.Cost > 0)
        && RefundWindow.Hours > 0 && RefundWindow.DailyLimit > 0
        && ConsumeRetryInterval > TimeSpan.Zero;

    /// <summary>Ekran sayısına göre profil analizi hakkı; en büyük kademeyi aşan sayı geçersizdir (<c>null</c>).</summary>
    public int? ProfileCost(int screens) =>
        screens <= 0 ? null : ProfileTiers.OrderBy(t => t.MaxScreens).FirstOrDefault(t => screens <= t.MaxScreens)?.Cost;

    public int MaxProfileScreens => ProfileTiers.Count == 0 ? 0 : ProfileTiers.Max(t => t.MaxScreens);
}
