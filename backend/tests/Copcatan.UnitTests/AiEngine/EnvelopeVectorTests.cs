using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Copcatan.BuildingBlocks.Security.Envelope;
using Microsoft.AspNetCore.WebUtilities;

namespace Copcatan.UnitTests.AiEngine;

/// <summary>
/// Zarf v1 çapraz dil vektörü (ADR-053): Node crypto ile üretilen istek sunucu tarafında açılır, yanıt aynı oturum
/// anahtarıyla doğrulanır. Aynı dosyayı Kotlin istemcisinin testi de kullanır; üç uygulama baytı baytına uyumludur.
/// </summary>
public sealed class EnvelopeVectorTests
{
    private sealed record Vector(
        string ServerPkcs8, string EphSpki, string Kid, string Rid, long Ts, string Method, string Path,
        string ReqIv, string ReqPlain, string ReqCt, long RespTs, string RespIv, string RespPlain, string RespCt);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static Vector Load() => JsonSerializer.Deserialize<Vector>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "envelope-v1-vector.json")),
        Web)!;

    [Fact]
    public void Node_vektoru_sunucu_turetmesiyle_acilir()
    {
        var v = Load();
        using var server = ECDiffieHellman.Create();
        server.ImportPkcs8PrivateKey(WebEncoders.Base64UrlDecode(v.ServerPkcs8), out _);
        using var peer = ECDiffieHellman.Create();
        var epk = WebEncoders.Base64UrlDecode(v.EphSpki);
        peer.ImportSubjectPublicKeyInfo(epk, out _);
        var shared = server.DeriveRawSecretAgreement(peer.PublicKey);
        var (reqKey, respKey) = EnvelopeCrypto.DeriveKeys(shared, v.Rid, epk);

        var request = EnvelopeCrypto.Open(reqKey, v.ReqIv, v.ReqCt, EnvelopeCrypto.Aad("req", v.Kid, v.Rid, v.Ts, v.Method, v.Path));
        Assert.Equal(v.ReqPlain, Encoding.UTF8.GetString(request));

        var response = EnvelopeCrypto.OpenResponse(
            new ClientEnvelopeSession(v.Kid, v.Rid, v.Method, v.Path, respKey),
            new EnvelopeResponse(EnvelopeCrypto.Version, v.Rid, v.RespTs, v.RespIv, v.RespCt));
        Assert.Equal(v.RespPlain, Encoding.UTF8.GetString(response));
    }

    [Fact]
    public void Baska_yol_icin_AAD_vektoru_acmaz()
    {
        var v = Load();
        using var server = ECDiffieHellman.Create();
        server.ImportPkcs8PrivateKey(WebEncoders.Base64UrlDecode(v.ServerPkcs8), out _);
        using var peer = ECDiffieHellman.Create();
        var epk = WebEncoders.Base64UrlDecode(v.EphSpki);
        peer.ImportSubjectPublicKeyInfo(epk, out _);
        var (reqKey, _) = EnvelopeCrypto.DeriveKeys(server.DeriveRawSecretAgreement(peer.PublicKey), v.Rid, epk);

        Assert.ThrowsAny<CryptographicException>(() =>
            EnvelopeCrypto.Open(reqKey, v.ReqIv, v.ReqCt, EnvelopeCrypto.Aad("req", v.Kid, v.Rid, v.Ts, v.Method, "/v1/suggestions/analyze")));
    }
}
