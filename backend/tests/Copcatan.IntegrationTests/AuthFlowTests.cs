using System.Net;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Infrastructure.Endpoints;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.IntegrationTests;

/// <summary>Google girişi, yaş kapısı, token rotasyonu ve oturum kapatma (§4.6, §7).</summary>
public sealed class AuthFlowTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AuthClient Client() => new(fixture.Factory.CreateClient());

    [Fact]
    public async Task Google_girisi_kullaniciyi_olusturur_ve_veriler_sifreli_saklanir()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var deviceId = AuthClient.NewDeviceId();

        var tokens = await client.SignInAsync(subject, deviceId, Ct, email: "Kisi@Example.com");

        Assert.True(tokens.IsNewUser);
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.InRange(tokens.ExpiresIn, 600, 900);
        using var me = await client.SendAuthorizedAsync(HttpMethod.Get, "/v1/me", tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var profile = await AuthClient.ReadAsync<MeResponse>(me, Ct);
        Assert.Equal(tokens.UserId, profile.Id);
        Assert.NotNull(profile.AdultConfirmedAt);
        Assert.Equal("2026-11", profile.TermsVersion);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var encryptor = scope.ServiceProvider.GetRequiredService<IFieldEncryptor>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == tokens.UserId, Ct);
        Assert.Equal("Kisi@Example.com", encryptor.Decrypt(user.EmailCiphertext!, user.EmailKeyVersion!.Value, IdentityCryptoPurposes.Email));
        Assert.Equal(encryptor.BlindIndex("KISI@EXAMPLE.COM", IdentityCryptoPurposes.Email), user.EmailBlindIndex);
        var device = await db.Devices.AsNoTracking().SingleAsync(d => d.UserId == tokens.UserId, Ct);
        Assert.Equal(deviceId, encryptor.Decrypt(device.IdentifierCiphertext, device.IdentifierKeyVersion, IdentityCryptoPurposes.DeviceIdentifier));
        var stored = await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == tokens.UserId, Ct);
        Assert.Equal(32, stored.TokenHash.Length);
        Assert.NotEqual(tokens.RefreshToken, Convert.ToBase64String(stored.TokenHash));
    }

    [Fact]
    public async Task Ayni_kullanici_tekrar_girince_yeni_hesap_acilmaz()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var deviceId = AuthClient.NewDeviceId();

        var first = await client.SignInAsync(subject, deviceId, Ct);
        var second = await client.SignInAsync(subject, deviceId, Ct);

        Assert.False(second.IsNewUser);
        Assert.Equal(first.UserId, second.UserId);
    }

    [Fact]
    public async Task Nonce_tek_kullanimlik()
    {
        var client = Client();
        var nonce = await client.GetNonceAsync(Ct);
        var token = TestGoogle.IdToken(AuthClient.NewSubject(), nonce);

        using var first = await client.SignInRawAsync(token, AuthClient.NewDeviceId(), Ct);
        using var replay = await client.SignInRawAsync(token, AuthClient.NewDeviceId(), Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal(AuthErrors.InvalidNonce, await AuthClient.ProblemCodeAsync(replay, Ct));
    }

    public static TheoryData<string> GecersizTokenlar => new(["aud", "iss", "exp", "key", "nonce-yok", "uydurma-nonce", "bozuk"]);

    [Theory]
    [MemberData(nameof(GecersizTokenlar))]
    public async Task Gecersiz_id_token_reddedilir(string kind)
    {
        var client = Client();
        var nonce = await client.GetNonceAsync(Ct);
        var subject = AuthClient.NewSubject();
        var token = kind switch
        {
            "aud" => TestGoogle.IdToken(subject, nonce, audience: "baska-istemci"),
            "iss" => TestGoogle.IdToken(subject, nonce, issuer: "https://evil.example"),
            "exp" => TestGoogle.IdToken(subject, nonce, expiresIn: TimeSpan.FromMinutes(-10)),
            "key" => TestGoogle.IdToken(subject, nonce, key: new RsaSecurityKey(System.Security.Cryptography.RSA.Create(2048)) { KeyId = "google-test-1" }),
            "nonce-yok" => TestGoogle.IdToken(subject, nonce: null),
            "uydurma-nonce" => TestGoogle.IdToken(subject, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"),
            _ => "eyJhbGciOiJub25lIn0.eyJzdWIiOiJ4In0.",
        };

        using var response = await client.SignInRawAsync(token, AuthClient.NewDeviceId(), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Yas_beyani_yoksa_hesap_acilmaz_cihaz_ve_google_hesabi_kilitlenir()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var deviceId = AuthClient.NewDeviceId();

        using var minor = await client.SignInRawAsync(TestGoogle.IdToken(subject, await client.GetNonceAsync(Ct)), deviceId, Ct, adult: false);
        Assert.Equal(HttpStatusCode.Forbidden, minor.StatusCode);
        Assert.Equal(AuthErrors.AgeRestricted, await AuthClient.ProblemCodeAsync(minor, Ct));

        // Aynı Google hesabı başka cihazdan "yetişkinim" dese de kilitli.
        using var sameAccount = await client.SignInRawAsync(TestGoogle.IdToken(subject, await client.GetNonceAsync(Ct)), AuthClient.NewDeviceId(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, sameAccount.StatusCode);

        // Aynı cihazdan başka Google hesabı da kilitli.
        using var sameDevice = await client.SignInRawAsync(TestGoogle.IdToken(AuthClient.NewSubject(), await client.GetNonceAsync(Ct)), deviceId, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, sameDevice.StatusCode);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        Assert.False(await db.Users.AnyAsync(u => u.GoogleSubject == subject, Ct));
    }

    [Fact]
    public async Task Istemci_yas_kapisi_reddi_cihazi_kilitler()
    {
        var client = Client();
        var deviceId = AuthClient.NewDeviceId();

        using var deny = await client.PostWithIntegrityAsync("/v1/auth/age-gate/deny", null, deviceId, Ct);
        Assert.Equal(HttpStatusCode.NoContent, deny.StatusCode);

        using var login = await client.SignInRawAsync(TestGoogle.IdToken(AuthClient.NewSubject(), await client.GetNonceAsync(Ct)), deviceId, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal(AuthErrors.AgeRestricted, await AuthClient.ProblemCodeAsync(login, Ct));
    }

    [Fact]
    public async Task Refresh_doner_ve_eski_token_yeniden_kullanilinca_tum_aile_iptal()
    {
        var client = Client();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), deviceId, Ct);

        using var rotated = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var next = await AuthClient.ReadAsync<TokenResponse>(rotated, Ct);
        Assert.NotEqual(tokens.RefreshToken, next.RefreshToken);

        using var reuse = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);

        // Yeniden kullanım tespitinden sonra meşru yeni token da geçersiz.
        using var afterReuse = await client.RefreshAsync(next.RefreshToken, deviceId, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Refresh_baska_cihazdan_gelirse_reddedilir_ve_aile_iptal()
    {
        var client = Client();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), deviceId, Ct);

        using var stolen = await client.RefreshAsync(tokens.RefreshToken, AuthClient.NewDeviceId(), Ct);
        using var original = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, stolen.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, original.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("kisa")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Gecersiz_refresh_token_401(string refreshToken)
    {
        using var response = await Client().RefreshAsync(refreshToken, AuthClient.NewDeviceId(), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_sonrasi_refresh_calismaz()
    {
        var client = Client();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), deviceId, Ct);

        using var logout = await client.SendAuthorizedAsync(HttpMethod.Post, "/v1/auth/logout", tokens.AccessToken, Ct);
        using var refresh = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Hesap_silme_talebi_oturumlari_kapatir_ve_girisi_engeller()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(subject, deviceId, Ct);

        using var delete = await client.SendAuthorizedAsync(HttpMethod.Delete, "/v1/me", tokens.AccessToken, Ct);
        using var refresh = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);
        using var login = await client.SignInRawAsync(TestGoogle.IdToken(subject, await client.GetNonceAsync(Ct)), deviceId, Ct);

        Assert.Equal(HttpStatusCode.Accepted, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal(AuthErrors.AccountDeletionPending, await AuthClient.ProblemCodeAsync(login, Ct));
        using var scope = fixture.Factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == tokens.UserId, Ct);
        Assert.NotNull(user.DeletionRequestedAt);
    }

    [Fact]
    public async Task Kaldirilan_cihazin_refresh_tokeni_calismaz_baska_kullanicinin_cihazi_404()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var phone = AuthClient.NewDeviceId();
        var tablet = AuthClient.NewDeviceId();
        var onPhone = await client.SignInAsync(subject, phone, Ct);
        var onTablet = await client.SignInAsync(subject, tablet, Ct);
        var stranger = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        using var list = await client.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/devices", onPhone.AccessToken, Ct);
        var devices = await AuthClient.ReadAsync<List<DeviceResponse>>(list, Ct);
        Assert.Equal(2, devices.Count);
        var tabletDevice = Assert.Single(devices, d => !d.IsCurrent);

        // IDOR: başka kullanıcı bu cihazı göremez/silemez.
        using var foreign = await client.SendAuthorizedAsync(HttpMethod.Delete, $"/v1/me/devices/{tabletDevice.Id}", stranger.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        using var revoke = await client.SendAuthorizedAsync(HttpMethod.Delete, $"/v1/me/devices/{tabletDevice.Id}", onPhone.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var refresh = await client.RefreshAsync(onTablet.RefreshToken, tablet, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        // Kaldırılan cihazdan yeniden giriş mümkün; eski token'lar iptal kalır.
        var again = await client.SignInAsync(subject, tablet, Ct);
        Assert.Equal(onPhone.UserId, again.UserId);
    }

    [Fact]
    public async Task Kullanici_basina_tek_cihaz_kaydi_tutulur()
    {
        var client = Client();
        var subject = AuthClient.NewSubject();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(subject, deviceId, Ct);
        await client.SignInAsync(subject, deviceId, Ct);

        using var scope = fixture.Factory.Services.CreateScope();
        var count = await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Devices.CountAsync(d => d.UserId == tokens.UserId, Ct);
        Assert.Equal(1, count);
    }
}
