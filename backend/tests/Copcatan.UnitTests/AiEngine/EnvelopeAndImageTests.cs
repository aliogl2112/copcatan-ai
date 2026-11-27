using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Copcatan.Suggestions.Infrastructure.Images;
using Microsoft.AspNetCore.WebUtilities;

namespace Copcatan.UnitTests.AiEngine;

public sealed class EnvelopeAndImageTests
{
    internal static byte[] Png(int width, int height, string? marker = null)
    {
        var data = new byte[33 + (marker?.Length ?? 0)];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(data, 0);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), (uint)height);
        if (marker is not null)
        {
            Encoding.ASCII.GetBytes(marker).CopyTo(data, 33);
        }

        return data;
    }

    [Fact]
    public void Istemci_ve_sunucu_ayni_anahtarlari_turetir_ve_yanit_ayri_anahtarla_acilir()
    {
        using var server = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var serverPublic = WebEncoders.Base64UrlEncode(server.ExportSubjectPublicKeyInfo());
        var now = DateTimeOffset.UtcNow;
        var plaintext = Encoding.UTF8.GetBytes("gizli ekran yükü");

        var (request, session) = EnvelopeCrypto.SealRequest(serverPublic, "env-1", plaintext, "POST", "/v1/suggestions/analyze", now);

        using var peer = ECDiffieHellman.Create();
        var epk = WebEncoders.Base64UrlDecode(request.Epk);
        peer.ImportSubjectPublicKeyInfo(epk, out _);
        var (reqKey, respKey) = EnvelopeCrypto.DeriveKeys(server.DeriveRawSecretAgreement(peer.PublicKey), request.Rid, epk);
        var opened = EnvelopeCrypto.Open(reqKey, request.Iv, request.Ct, EnvelopeCrypto.Aad("req", request.Kid, request.Rid, request.Ts, "POST", "/v1/suggestions/analyze"));
        Assert.Equal(plaintext, opened);
        Assert.DoesNotContain("gizli", request.Ct, StringComparison.Ordinal);

        // AAD'ye bağlı: başka yol, zaman damgası veya yönle açılmaz.
        Assert.ThrowsAny<CryptographicException>(() => EnvelopeCrypto.Open(reqKey, request.Iv, request.Ct, EnvelopeCrypto.Aad("req", request.Kid, request.Rid, request.Ts, "POST", "/v1/suggestions/refine")));
        Assert.ThrowsAny<CryptographicException>(() => EnvelopeCrypto.Open(reqKey, request.Iv, request.Ct, EnvelopeCrypto.Aad("req", request.Kid, request.Rid, request.Ts + 1, "POST", "/v1/suggestions/analyze")));
        Assert.ThrowsAny<CryptographicException>(() => EnvelopeCrypto.Open(respKey, request.Iv, request.Ct, EnvelopeCrypto.Aad("req", request.Kid, request.Rid, request.Ts, "POST", "/v1/suggestions/analyze")));

        var (iv, ct) = EnvelopeCrypto.Seal(respKey, "yanıt"u8, EnvelopeCrypto.Aad("resp", "env-1", request.Rid, 5, "POST", "/v1/suggestions/analyze"));
        Assert.Equal("yanıt"u8.ToArray(), EnvelopeCrypto.OpenResponse(session, new EnvelopeResponse(1, request.Rid, 5, iv, ct)));
        Assert.ThrowsAny<CryptographicException>(() => EnvelopeCrypto.OpenResponse(session, new EnvelopeResponse(1, "baska-istek-kimligi-0000", 5, iv, ct)));
    }

    [Fact]
    public void Analiz_cercevesi_baslik_ve_gorseli_ayirir()
    {
        var image = Png(100, 200);
        var frame = AnalyzeFrame.Write(new AnalyzeRequestHeader("tr", true, 29, null), image);

        Assert.True(AnalyzeFrame.TryRead(frame, out var header, out var body));
        Assert.Equal("tr", header!.Language);
        Assert.True(header.DetectLanguage);
        Assert.Equal(29, header.OtherPartyAge);
        Assert.Equal(image, body.ToArray());
        Assert.False(AnalyzeFrame.TryRead(new byte[] { 0, 0, 0, 99, 1 }, out _, out _));
    }

    [Fact]
    public void Gorsel_turu_magic_bytes_ve_boyut_ile_dogrulanir()
    {
        Assert.Equal(new ImageInfo("image/png", 1080, 2400), ImageInspector.Inspect(Png(1080, 2400)));
        Assert.Null(ImageInspector.Inspect(Png(5000, 100)));
        Assert.Null(ImageInspector.Inspect(Png(4096, 4000)));
        Assert.Null(ImageInspector.Inspect("GIF89a-sahte-icerik-burada-uzun-uzun"u8));
        Assert.Null(ImageInspector.Inspect([]));

        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x09, 0x60, 0x04, 0x38, 0x03, 0x00, 0x00, 0x00];
        Assert.Equal(new ImageInfo("image/jpeg", 1080, 2400), ImageInspector.Inspect(jpeg));

        var webp = new byte[30];
        "RIFF"u8.CopyTo(webp);
        "WEBPVP8X"u8.CopyTo(webp.AsSpan(8));
        webp[24] = 0x37;
        webp[25] = 0x04;
        webp[27] = 0x5F;
        webp[28] = 0x09;
        Assert.Equal(new ImageInfo("image/webp", 1080, 2400), ImageInspector.Inspect(webp));
    }
}
