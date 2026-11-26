using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.BuildingBlocks.Security.Tokens;

/// <summary>
/// ES256 imza anahtarları. Aktif anahtar imzalar; listedeki tüm anahtarlar doğrular. Rotasyon: yeni anahtarı
/// listeye ekle → dağıt → <c>ActiveKid</c>'i çevir → eski token ömrü (≤ 15 dk) dolunca eskiyi çıkar.
/// </summary>
public sealed class JwtSigningKeyRing
{
    public const string EphemeralKid = "dev-ephemeral";

    private readonly Dictionary<string, ECDsaSecurityKey> _keys = new(StringComparer.Ordinal);

    public JwtSigningKeyRing(IOptions<JwtOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var o = options.Value;
        if (o.SigningKeys.Count == 0)
        {
            // Yalnızca Development/Testing'e izin verilir (JwtSetup doğrular).
            _keys[EphemeralKid] = new ECDsaSecurityKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = EphemeralKid };
            Active = new SigningCredentials(_keys[EphemeralKid], SecurityAlgorithms.EcdsaSha256);
            return;
        }

        foreach (var key in o.SigningKeys)
        {
            var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(key.PrivateKeyPem);
            if (ecdsa.KeySize != 256)
            {
                throw new InvalidOperationException($"JWT anahtarı '{key.Kid}' P-256 olmalı.");
            }

            _keys[key.Kid] = new ECDsaSecurityKey(ecdsa) { KeyId = key.Kid };
        }

        var activeKid = o.ActiveKid ?? throw new InvalidOperationException("Jwt:ActiveKid tanımlı değil.");
        Active = new SigningCredentials(
            _keys.TryGetValue(activeKid, out var active) ? active : throw new InvalidOperationException("Jwt:ActiveKid anahtarlarda yok."),
            SecurityAlgorithms.EcdsaSha256);
    }

    public SigningCredentials Active { get; }

    public IEnumerable<SecurityKey> ValidationKeys => _keys.Values;

    /// <summary><c>kid</c> bilinmiyorsa boş döner (token reddedilir).</summary>
    public IEnumerable<SecurityKey> Resolve(string? kid) =>
        kid is not null && _keys.TryGetValue(kid, out var key) ? [key] : [];
}
