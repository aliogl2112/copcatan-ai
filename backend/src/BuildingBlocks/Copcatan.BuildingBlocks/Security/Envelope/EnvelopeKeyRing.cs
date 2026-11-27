using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Security.Envelope;

/// <summary>
/// Sunucu ECDH anahtarları (<c>kid</c> ile rotasyon) ve genel anahtarı imzalayan ES256 anahtarı. Yapılandırma yoksa
/// yalnızca Development/Testing'de süreç ömürlü geçici anahtar üretilir (doğrulama <see cref="EnvelopeSetup"/>'ta).
/// </summary>
public sealed class EnvelopeKeyRing : IDisposable
{
    public const string EphemeralKid = "env-dev-ephemeral";

    private readonly Dictionary<string, ECDiffieHellman> _keys = new(StringComparer.Ordinal);

    public EnvelopeKeyRing(IOptions<EnvelopeOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var o = options.Value;
        if (o.Keys.Count == 0)
        {
            _keys[EphemeralKid] = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            ActiveKid = EphemeralKid;
        }
        else
        {
            foreach (var key in o.Keys)
            {
                var ecdh = ECDiffieHellman.Create();
                ecdh.ImportFromPem(key.PrivateKeyPem);
                if (ecdh.KeySize != 256)
                {
                    throw new InvalidOperationException($"Zarf anahtarı '{key.Kid}' P-256 olmalı.");
                }

                _keys[key.Kid] = ecdh;
            }

            ActiveKid = o.ActiveKid is { } kid && _keys.ContainsKey(kid)
                ? kid
                : throw new InvalidOperationException("Envelope:ActiveKid anahtarlarda yok.");
        }

        Signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!string.IsNullOrWhiteSpace(o.SigningKeyPem))
        {
            Signer.ImportFromPem(o.SigningKeyPem);
        }

        ActivePublicKey = _keys[ActiveKid].ExportSubjectPublicKeyInfo();
    }

    public string ActiveKid { get; }

    public byte[] ActivePublicKey { get; }

    /// <summary>Genel anahtar imzalayıcı; genel yarısı mobil uygulamaya sabitlenir.</summary>
    public ECDsa Signer { get; }

    public ECDiffieHellman? Find(string kid) => _keys.GetValueOrDefault(kid);

    public void Dispose()
    {
        foreach (var key in _keys.Values)
        {
            key.Dispose();
        }

        Signer.Dispose();
    }
}
