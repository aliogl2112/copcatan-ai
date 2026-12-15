using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Copcatan.BuildingBlocks.Security.Envelope;

public static class EnvelopeErrors
{
    public const string Invalid = "envelope_invalid";
    public const string UnknownKey = "envelope_unknown_key";
    public const string Stale = "envelope_stale";
    public const string Replay = "envelope_replay";
}

/// <summary>Açılmış istek: düz metin yalnızca bellekte; oturum yanıt anahtarını tutar ve dispose'da sıfırlanır.</summary>
public sealed class EnvelopeSession(string kid, string rid, string method, string path, byte[] responseKey) : IDisposable
{
    public string Kid { get; } = kid;

    public string Rid { get; } = rid;

    public string Method { get; } = method;

    public string Path { get; } = path;

    internal byte[] ResponseKey { get; } = responseKey;

    public void Dispose() => CryptographicOperations.ZeroMemory(ResponseKey);
}

public sealed record EnvelopeOpenResult(byte[]? Plaintext, EnvelopeSession? Session, string? Error);

/// <summary>Sunucu tarafı zarf işlemleri: aç (zaman + replay + AEAD), mühürle, imzalı genel anahtar.</summary>
public sealed partial class EnvelopeService(EnvelopeKeyRing ring, IConnectionMultiplexer redis, IOptionsMonitor<EnvelopeOptions> options, TimeProvider time)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, MaxDepth = 4 };

    public async Task<EnvelopeOpenResult> OpenAsync(ReadOnlyMemory<byte> body, string method, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        EnvelopeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<EnvelopeRequest>(body.Span, Json);
        }
        catch (JsonException)
        {
            return Fail(EnvelopeErrors.Invalid);
        }

        if (request is null || request.V != EnvelopeCrypto.Version || request.Kid is null || request.Epk is null
            || request.Iv is null || request.Ct is null || request.Rid is null || !RidPattern().IsMatch(request.Rid))
        {
            return Fail(EnvelopeErrors.Invalid);
        }

        var key = ring.Find(request.Kid);
        if (key is null)
        {
            return Fail(EnvelopeErrors.UnknownKey);
        }

        var skew = options.CurrentValue.MaxClockSkew;
        var sent = DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(request.Ts, 0, 253_402_300_799_000));
        if ((time.GetUtcNow() - sent).Duration() > skew)
        {
            return Fail(EnvelopeErrors.Stale);
        }

        byte[] shared;
        byte[] epk;
        try
        {
            epk = WebEncoders.Base64UrlDecode(request.Epk);
            using var peer = ECDiffieHellman.Create();
            peer.ImportSubjectPublicKeyInfo(epk, out _);
            if (peer.KeySize != 256)
            {
                return Fail(EnvelopeErrors.Invalid);
            }

            shared = key.DeriveRawSecretAgreement(peer.PublicKey);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return Fail(EnvelopeErrors.Invalid);
        }

        var (reqKey, respKey) = EnvelopeCrypto.DeriveKeys(shared, request.Rid, epk);
        CryptographicOperations.ZeroMemory(shared);
        byte[] plaintext;
        try
        {
            plaintext = EnvelopeCrypto.Open(reqKey, request.Iv, request.Ct, EnvelopeCrypto.Aad("req", request.Kid, request.Rid, request.Ts, method, path));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            CryptographicOperations.ZeroMemory(respKey);
            return Fail(EnvelopeErrors.Invalid);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(reqKey);
        }

        // İstek kimliği bir kez kullanılır (zaman penceresi boyunca); Redis yoksa kapalı başarısız olur.
        var replayKey = "env:" + WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(request.Kid + "\n" + request.Rid)));
        if (!await redis.GetDatabase().StringSetAsync(replayKey, 1, skew * 2, When.NotExists).WaitAsync(cancellationToken).ConfigureAwait(false))
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(respKey);
            return Fail(EnvelopeErrors.Replay);
        }

        return new EnvelopeOpenResult(plaintext, new EnvelopeSession(request.Kid, request.Rid, method, path, respKey), null);
    }

    public EnvelopeResponse Seal(EnvelopeSession session, ReadOnlySpan<byte> plaintext)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ts = time.GetUtcNow().ToUnixTimeMilliseconds();
        var (iv, ct) = EnvelopeCrypto.Seal(session.ResponseKey, plaintext, EnvelopeCrypto.Aad("resp", session.Kid, session.Rid, ts, session.Method, session.Path));
        return new EnvelopeResponse(EnvelopeCrypto.Version, session.Rid, ts, iv, ct);
    }

    public EnvelopePublicKey PublicKey()
    {
        var publicKey = WebEncoders.Base64UrlEncode(ring.ActivePublicKey);
        var now = time.GetUtcNow();
        var expires = (now + options.CurrentValue.PublicKeyLifetime).ToUnixTimeSeconds();
        var payload = Encoding.UTF8.GetBytes(EnvelopeCrypto.KeySignaturePayload(ring.ActiveKid, publicKey, expires));
        var signature = ring.Signer.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return new EnvelopePublicKey(ring.ActiveKid, EnvelopeCrypto.Algorithm, publicKey, expires, WebEncoders.Base64UrlEncode(signature), now.ToUnixTimeMilliseconds());
    }

    private static EnvelopeOpenResult Fail(string error) => new(null, null, error);

    [GeneratedRegex("^[A-Za-z0-9_-]{16,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex RidPattern();
}
