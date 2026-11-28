using System.Net;

namespace Copcatan.IntegrationTests;

public sealed class HealthEndpointTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_200_doner()
    {
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Ready_veritabani_hazirken_200_doner()
    {
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_veritabanina_ulasilamazsa_503_ve_ayrinti_vermez()
    {
        // Port 1 kapalı: bağlantı hemen reddedilir. Parola yok, sır değil.
        await using var factory = new ApiFactory(
            "Server=127.0.0.1,1;Database=Copcatan;User Id=nobody;Connect Timeout=2;TrustServerCertificate=true",
            fixture.RedisConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Guvenlik_basliklari_eklenir_sunucu_basligi_yok()
    {
        using var client = fixture.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Bilinmeyen_uc_anonim_401_girisli_404_problem_details_doner()
    {
        // Varsayılan-reddet: anonim istemci uç var/yok ayrımını göremez.
        var client = new AuthClient(fixture.Factory.CreateClient());
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        using var anonymous = await client.Http.GetAsync(new Uri("/yok", UriKind.Relative), Ct);
        using var signedIn = await client.SendAuthorizedAsync(HttpMethod.Get, "/yok", tokens.AccessToken, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, signedIn.StatusCode);
        Assert.Equal("application/problem+json", signedIn.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Ready_redise_ulasilamazsa_503()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, "127.0.0.1:1,connectTimeout=500");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
