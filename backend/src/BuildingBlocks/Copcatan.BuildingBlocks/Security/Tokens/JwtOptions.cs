namespace Copcatan.BuildingBlocks.Security.Tokens;

/// <summary>
/// Kendi access JWT'miz (§7, ADR-014): ES256, <c>kid</c> ile birden çok anahtar (rotasyon).
/// Özel anahtarlar Key Vault sırrından ortam değişkeni olarak gelir; repoda yoktur.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public static readonly TimeSpan MinAccessTokenLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxAccessTokenLifetime = TimeSpan.FromMinutes(15);

    public string Issuer { get; set; } = "https://api.copcatan.ai";

    public string Audience { get; set; } = "copcatan-mobile";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);

    /// <summary>İmzalamada kullanılan anahtar; diğerleri yalnızca doğrulama için kalır.</summary>
    public string? ActiveKid { get; set; }

    public IList<JwtSigningKeyOptions> SigningKeys { get; } = [];
}

public sealed class JwtSigningKeyOptions
{
    public string Kid { get; set; } = string.Empty;

    /// <summary>EC P-256 özel anahtar, PKCS#8 PEM. Sır: yalnızca Key Vault / user-secrets.</summary>
    public string PrivateKeyPem { get; set; } = string.Empty;
}
