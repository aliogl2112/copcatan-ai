using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Copcatan.BuildingBlocks.Security.Envelope;

/// <summary>İstek zarfı (JSON). <c>epk</c>: istemcinin geçici ECDH P-256 genel anahtarı (SPKI DER, base64url).</summary>
public sealed record EnvelopeRequest(int V, string Kid, string Epk, string Rid, long Ts, string Iv, string Ct);

/// <summary>Yanıt zarfı; aynı paylaşılan sırdan ayrı bir anahtarla şifrelenir.</summary>
public sealed record EnvelopeResponse(int V, string Rid, long Ts, string Iv, string Ct);

/// <summary>
/// İmzalı sunucu genel anahtarı; istemci imzayı sabitlenmiş ES256 anahtarıyla doğrular. <c>ServerTime</c> (Unix ms, imzasız):
/// saati yanlış cihaz zarf zaman damgasını sunucu saatine göre düzeltir (ADR-063); kayma denetimi sunucuda değişmez.
/// </summary>
public sealed record EnvelopePublicKey(string Kid, string Alg, string PublicKey, long ExpiresAt, string Signature, long ServerTime);

/// <summary>
/// Protokol v1: istek başına geçici ECDH P-256 → ortak sır → HKDF-SHA256 (salt = istek kimliği, info = etiket + epk)
/// → AES-256-GCM. AAD = sürüm + yön + kid + istek kimliği + zaman damgası + metot/yol. İstek ve yanıt anahtarları ayrıdır.
/// İstemci tarafı (<see cref="SealRequest"/>, <see cref="OpenResponse"/>) mobil uygulama için referans ve testtir.
/// </summary>
public static class EnvelopeCrypto
{
    public const int Version = 1;
    public const string Algorithm = "ECDH-P256+HKDF-SHA256+A256GCM";
    public const int IvLength = 12;
    public const int TagLength = 16;
    private const string Label = "copcatan-envelope-v1";

    public static (byte[] RequestKey, byte[] ResponseKey) DeriveKeys(byte[] sharedSecret, string rid, ReadOnlySpan<byte> ephemeralSpki)
    {
        ArgumentNullException.ThrowIfNull(sharedSecret);
        var salt = Encoding.UTF8.GetBytes(rid);
        var reqKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, salt, [.. Encoding.UTF8.GetBytes(Label + " req\n"), .. ephemeralSpki]);
        var respKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, salt, [.. Encoding.UTF8.GetBytes(Label + " resp\n"), .. ephemeralSpki]);
        return (reqKey, respKey);
    }

    public static byte[] Aad(string direction, string kid, string rid, long ts, string method, string path) =>
        Encoding.UTF8.GetBytes($"{Label}\n{direction}\n{kid}\n{rid}\n{ts}\n{method.ToUpperInvariant()} {path}");

    public static (string Iv, string Ct) Seal(byte[] key, ReadOnlySpan<byte> plaintext, byte[] aad)
    {
        var iv = RandomNumberGenerator.GetBytes(IvLength);
        var output = new byte[plaintext.Length + TagLength];
        using (var gcm = new AesGcm(key, TagLength))
        {
            gcm.Encrypt(iv, plaintext, output.AsSpan(0, plaintext.Length), output.AsSpan(plaintext.Length), aad);
        }

        return (WebEncoders.Base64UrlEncode(iv), WebEncoders.Base64UrlEncode(output));
    }

    /// <exception cref="CryptographicException">Etiket doğrulanmadı (yanlış anahtar, AAD veya bozulmuş veri).</exception>
    public static byte[] Open(byte[] key, string iv, string ct, byte[] aad)
    {
        var ivBytes = WebEncoders.Base64UrlDecode(iv);
        var data = WebEncoders.Base64UrlDecode(ct);
        if (ivBytes.Length != IvLength || data.Length < TagLength)
        {
            throw new CryptographicException("Zarf biçimi geçersiz.");
        }

        var plaintext = new byte[data.Length - TagLength];
        using var gcm = new AesGcm(key, TagLength);
        gcm.Decrypt(ivBytes, data.AsSpan(0, plaintext.Length), data.AsSpan(plaintext.Length), plaintext, aad);
        return plaintext;
    }

    public static string KeySignaturePayload(string kid, string publicKey, long expiresAt) =>
        $"copcatan-envelope-key-v1\n{kid}\n{publicKey}\n{expiresAt}";

    /// <summary>İstemci: zarfı mühürler; yanıtı açmak için oturumu döner.</summary>
    public static (EnvelopeRequest Request, ClientEnvelopeSession Session) SealRequest(
        string serverPublicKey, string kid, ReadOnlySpan<byte> plaintext, string method, string path, DateTimeOffset now, string? rid = null)
    {
        using var server = ECDiffieHellman.Create();
        server.ImportSubjectPublicKeyInfo(WebEncoders.Base64UrlDecode(serverPublicKey), out _);
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var epk = ephemeral.ExportSubjectPublicKeyInfo();
        rid ??= WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(18));
        var shared = ephemeral.DeriveRawSecretAgreement(server.PublicKey);
        var (reqKey, respKey) = DeriveKeys(shared, rid, epk);
        CryptographicOperations.ZeroMemory(shared);
        var ts = now.ToUnixTimeMilliseconds();
        var (iv, ct) = Seal(reqKey, plaintext, Aad("req", kid, rid, ts, method, path));
        CryptographicOperations.ZeroMemory(reqKey);
        return (new EnvelopeRequest(Version, kid, WebEncoders.Base64UrlEncode(epk), rid, ts, iv, ct), new ClientEnvelopeSession(kid, rid, method, path, respKey));
    }

    /// <summary>İstemci: yanıt zarfını açar.</summary>
    public static byte[] OpenResponse(ClientEnvelopeSession session, EnvelopeResponse response)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(response);
        if (response.V != Version || !string.Equals(response.Rid, session.Rid, StringComparison.Ordinal))
        {
            throw new CryptographicException("Yanıt bu isteğe ait değil.");
        }

        return Open(session.ResponseKey, response.Iv, response.Ct, Aad("resp", session.Kid, session.Rid, response.Ts, session.Method, session.Path));
    }
}

public sealed record ClientEnvelopeSession(string Kid, string Rid, string Method, string Path, byte[] ResponseKey);
