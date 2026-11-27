namespace Copcatan.BuildingBlocks.Security.Envelope;

/// <summary>
/// Uygulama katmanı zarf şifrelemesi (§8, ADR-019): ekran görüntüsü yükü ve öneri yanıtları TLS'i sonlandıran
/// CDN/WAF/LB katmanlarında açık görünmez. Özel anahtarlar Key Vault sırrından gelir; repoda yoktur.
/// </summary>
public sealed class EnvelopeOptions
{
    public const string SectionName = "Envelope";

    /// <summary>Yeni isteklerde istemciye verilen anahtar; listedeki diğerleri yalnızca çözmede kalır (rotasyon).</summary>
    public string? ActiveKid { get; set; }

    public IList<EnvelopeKeyOptions> Keys { get; } = [];

    /// <summary>Sunucu genel anahtarını imzalayan ES256 anahtarı (PKCS#8 PEM). Genel yarısı uygulamaya sabitlenir.</summary>
    public string? SigningKeyPem { get; set; }

    /// <summary>İstek zaman damgası için izin verilen sapma; dışı reddedilir, içi replay deposunda tutulur.</summary>
    public TimeSpan MaxClockSkew { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>İstemcinin genel anahtarı önbellekleyebileceği süre (imzalı <c>expires_at</c>).</summary>
    public TimeSpan PublicKeyLifetime { get; set; } = TimeSpan.FromHours(24);
}

public sealed class EnvelopeKeyOptions
{
    public string Kid { get; set; } = string.Empty;

    /// <summary>ECDH P-256 özel anahtar, PKCS#8 PEM. Sır.</summary>
    public string PrivateKeyPem { get; set; } = string.Empty;
}
