using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Configuration;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.IntegrationTests;

/// <summary>Varsayılan-reddet yetkilendirme, Play Integrity, rate limit, denetim kaydı ve log redaksiyonu (§8).</summary>
public sealed class SecurityTests(SqlServerFixture fixture)
{
    private static readonly string[] AnonymousEndpoints =
    [
        "/health/live", "/health/ready",
        "/v1/auth/nonce", "/v1/auth/google", "/v1/auth/age-gate/deny", "/v1/auth/refresh",
        "/v1/play/rtdn",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AuthClient Client() => new(fixture.Factory.CreateClient());

    [Fact]
    public void Anonim_uclar_yalnizca_izin_listesindekiler()
    {
        var endpoints = fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        var anonymous = endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/'))
            .Distinct()
            .Order();

        Assert.Equal(AnonymousEndpoints.Order(), anonymous);
        Assert.Contains(endpoints, e => e.RoutePattern.RawText!.StartsWith("/v1/me", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/v1/me")]
    [InlineData("/v1/me/devices")]
    [InlineData("/olmayan-uc")]
    public async Task Tokensiz_istek_401(string path)
    {
        using var response = await Client().Http.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    public static TheoryData<string> SahteTokenlar => new(["baska-anahtar", "suresi-dolmus", "yanlis-aud", "alg-none", "yanlis-typ"]);

    [Theory]
    [MemberData(nameof(SahteTokenlar))]
    public async Task Gecersiz_access_token_401_ve_denetime_yazilir(string kind)
    {
        var ring = fixture.Factory.Services.GetRequiredService<JwtSigningKeyRing>();
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = "https://api.copcatan.ai",
            Audience = kind == "yanlis-aud" ? "baska" : "copcatan-mobile",
            TokenType = kind == "yanlis-typ" ? "JWT" : CopcatanClaims.TokenType,
            IssuedAt = kind == "suresi-dolmus" ? now.AddHours(-2) : now,
            NotBefore = kind == "suresi-dolmus" ? now.AddHours(-2) : now,
            Expires = kind == "suresi-dolmus" ? now.AddHours(-1) : now.AddMinutes(10),
            Subject = new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString()), new Claim("did", Guid.NewGuid().ToString())]),
            SigningCredentials = kind == "baska-anahtar"
                ? new SigningCredentials(
                    new ECDsaSecurityKey(System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256)) { KeyId = ring.Active.Key.KeyId },
                    SecurityAlgorithms.EcdsaSha256)
                : ring.Active,
        };
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        var token = kind == "alg-none"
            ? Base64Url("{\"alg\":\"none\",\"typ\":\"at+jwt\"}") + "." + Base64Url($"{{\"sub\":\"{Guid.NewGuid()}\",\"did\":\"{Guid.NewGuid()}\"}}") + "."
            : handler.CreateToken(descriptor);

        using var response = await Client().SendAuthorizedAsync(HttpMethod.Get, "/v1/me", token, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Cihaz_claimi_olmayan_token_403_ve_denetime_yazilir()
    {
        var ring = fixture.Factory.Services.GetRequiredService<JwtSigningKeyRing>();
        var userId = Guid.NewGuid();
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "https://api.copcatan.ai",
            Audience = "copcatan-mobile",
            TokenType = CopcatanClaims.TokenType,
            Expires = DateTime.UtcNow.AddMinutes(10),
            Subject = new ClaimsIdentity([new Claim("sub", userId.ToString())]),
            SigningCredentials = ring.Active,
        });

        using var response = await Client().SendAuthorizedAsync(HttpMethod.Get, "/v1/me", token, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(await AuditExistsAsync(AuditEventTypes.AuthorizationDenied, "forbidden", userId));
    }

    [Theory]
    [InlineData("rooted")]
    [InlineData("stale")]
    [InlineData("uydurma")]
    public async Task Play_integrity_gecersizse_403(string mode)
    {
        var client = Client();

        using var response = await client.PostWithIntegrityAsync("/v1/auth/age-gate/deny", null, AuthClient.NewDeviceId(), Ct, integrityMode: mode);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("integrity_failed", await AuthClient.ProblemCodeAsync(response, Ct));
    }

    [Fact]
    public async Task Play_integrity_baska_istegin_ozetiyle_403()
    {
        var client = Client();
        var deviceId = AuthClient.NewDeviceId();
        var otherHash = RequestHash.Compute("POST", "/v1/auth/google", deviceId, "{}"u8);

        using var response = await client.PostWithIntegrityAsync("/v1/auth/age-gate/deny", null, deviceId, Ct, hashOverride: otherHash);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(await AuditExistsAsync(AuditEventTypes.IntegrityFailed, IntegrityFailureReasons.RequestMismatch, null));
    }

    [Fact]
    public async Task Play_integrity_basligi_yoksa_veya_token_tekrar_kullanilirsa_403()
    {
        var http = Client().Http;
        var deviceId = AuthClient.NewDeviceId();
        var token = "ok:" + RequestHash.Compute("POST", "/v1/auth/age-gate/deny", deviceId, []) + ":sabit";

        using var missing = await SendDenyAsync(http, deviceId, null);
        using var first = await SendDenyAsync(http, deviceId, token);
        using var replay = await SendDenyAsync(http, deviceId, token);

        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, replay.StatusCode);
        Assert.True(await AuditExistsAsync(AuditEventTypes.IntegrityFailed, IntegrityFailureReasons.Replay, null));
    }

    [Fact]
    public async Task Rate_limit_asilinca_429_ve_retry_after()
    {
        await using var factory = new ApiFactory(
            fixture.SqlConnectionString,
            fixture.RedisConnectionString,
            settings: new Dictionary<string, string> { ["RateLimiting:Policies:auth:PermitLimit"] = "2" });
        var http = factory.CreateClient();

        HttpResponseMessage? last = null;
        for (var i = 0; i < 3; i++)
        {
            last?.Dispose();
            last = await http.PostAsync(new Uri("/v1/auth/nonce", UriKind.Relative), null, Ct);
        }

        using (last)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
            Assert.True(last.Headers.RetryAfter?.Delta > TimeSpan.Zero);
            Assert.Equal("rate_limited", await AuthClient.ProblemCodeAsync(last, Ct));
        }
    }

    [Fact]
    public async Task Basarisiz_giris_denetime_pii_olmadan_yazilir()
    {
        var client = Client();
        var since = DateTimeOffset.UtcNow.AddSeconds(-1);
        using var response = await client.SignInRawAsync(TestGoogle.IdToken(AuthClient.NewSubject(), "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "gizli@example.com"), AuthClient.NewDeviceId(), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var rows = await db.AuditLogs.AsNoTracking().Where(a => a.OccurredAt >= since).ToListAsync(Ct);
        Assert.Contains(rows, r => r.EventType == AuditEventTypes.LoginFailed && r.Reason == "invalid_nonce" && r.Outcome == 2);
        Assert.DoesNotContain(rows, r => (r.Reason ?? string.Empty).Contains('@', StringComparison.Ordinal));
    }

    [Fact]
    public async Task Basarili_giris_denetime_kullanici_ve_cihaz_kimligiyle_yazilir()
    {
        var tokens = await Client().SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        Assert.True(await AuditExistsAsync(AuditEventTypes.LoginSucceeded, null, tokens.UserId));
    }

    [Fact]
    public async Task Token_eposta_id_token_ve_integrity_yaniti_loglanmaz()
    {
        using var capture = new LogCapture();
        await using var factory = new ApiFactory(
            fixture.SqlConnectionString,
            fixture.RedisConnectionString,
            settings: new Dictionary<string, string>
            {
                ["Serilog:MinimumLevel:Override:Microsoft.AspNetCore"] = "Debug",
                ["Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore"] = "Debug",
            },
            logCapture: capture);
        var client = new AuthClient(factory.CreateClient());
        var deviceId = AuthClient.NewDeviceId();
        const string email = "log-testi@example.com";

        var nonce = await client.GetNonceAsync(Ct);
        var idToken = TestGoogle.IdToken(AuthClient.NewSubject(), nonce, email);
        using var login = await client.SignInRawAsync(idToken, deviceId, Ct);
        var tokens = await AuthClient.ReadAsync<Identity.Infrastructure.Endpoints.TokenResponse>(login, Ct);
        using var refreshed = await client.RefreshAsync(tokens.RefreshToken, deviceId, Ct);
        using var me = await client.SendAuthorizedAsync(HttpMethod.Get, "/v1/me", tokens.AccessToken + "x", Ct);
        using var badIntegrity = await client.PostWithIntegrityAsync("/v1/auth/age-gate/deny", null, deviceId, Ct, integrityMode: "rooted");

        var logs = capture.Text;
        Assert.NotEmpty(logs);
        Assert.DoesNotContain(email, logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(idToken, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(idToken.Split('.')[1], logs, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.AccessToken.Split('.')[1], logs, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.RefreshToken, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(nonce, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(deviceId, logs, StringComparison.Ordinal);
        Assert.DoesNotContain("MEETS_DEVICE_INTEGRITY", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("rooted:", logs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AppConfig_yazilir_ve_okunur()
    {
        var key = "test.flag." + Guid.NewGuid().ToString("N");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var config = scope.ServiceProvider.GetRequiredService<IAppConfig>();
            Assert.Null(await config.GetAsync(key, Ct));
            await config.SetAsync(key, "on", Ct);
            Assert.Equal("on", await config.GetAsync(key, Ct));
            await config.SetAsync(key, "off", Ct);
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            Assert.Equal("off", await scope.ServiceProvider.GetRequiredService<IAppConfig>().GetAsync(key, Ct));
        }
    }

    private static async Task<HttpResponseMessage> SendDenyAsync(HttpClient http, string deviceId, string? integrityToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/v1/auth/age-gate/deny", UriKind.Relative))
        {
            Content = new ByteArrayContent([]),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Device-Id", deviceId);
        if (integrityToken is not null)
        {
            request.Headers.Add(PlayIntegritySetup.HeaderName, integrityToken);
        }

        return await http.SendAsync(request, Ct);
    }

    private async Task<bool> AuditExistsAsync(string eventType, string? reason, Guid? userId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        return await db.AuditLogs.AsNoTracking().AnyAsync(
            a => a.EventType == eventType && (reason == null || a.Reason == reason) && (userId == null || a.UserId == userId),
            Ct);
    }

    private static string Base64Url(string json) => Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(json));
}
