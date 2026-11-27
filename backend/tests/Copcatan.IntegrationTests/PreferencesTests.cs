using System.Net;
using Copcatan.Identity.Infrastructure.Endpoints;

namespace Copcatan.IntegrationTests;

/// <summary><c>PATCH /v1/me/preferences</c>: dil/tema yalnızca tercih olarak yazılır (§10).</summary>
public sealed class PreferencesTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AuthClient Client() => new(fixture.Factory.CreateClient());

    [Fact]
    public async Task Kismi_guncelleme_yalnizca_verilen_alanlari_degistirir()
    {
        var client = Client();
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        using var first = await client.PatchJsonAsync("/v1/me/preferences", new { language = "tr", theme = "dark" }, tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var second = await client.PatchJsonAsync("/v1/me/preferences", new { detectMessageLanguage = true }, tokens.AccessToken, Ct);
        var prefs = await AuthClient.ReadAsync<PreferencesResponse>(second, Ct);
        Assert.Equal(new PreferencesResponse("tr", "dark", true), prefs);

        using var me = await client.SendAuthorizedAsync(HttpMethod.Get, "/v1/me", tokens.AccessToken, Ct);
        var profile = await AuthClient.ReadAsync<MeResponse>(me, Ct);
        Assert.Equal(new PreferencesResponse("tr", "dark", true), profile.Preferences);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"language\":\"de\"}")]
    [InlineData("{\"language\":\"TR\"}")]
    [InlineData("{\"theme\":\"blue\"}")]
    [InlineData("{\"language\":\"' OR 1=1 --\"}")]
    public async Task Gecersiz_tercih_400_ve_hicbir_alan_yazilmaz(string json)
    {
        var client = Client();
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        using var bad = await client.PatchRawAsync("/v1/me/preferences", json, tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("invalid_request", await AuthClient.ProblemCodeAsync(bad, Ct));

        using var me = await client.SendAuthorizedAsync(HttpMethod.Get, "/v1/me", tokens.AccessToken, Ct);
        var profile = await AuthClient.ReadAsync<MeResponse>(me, Ct);
        Assert.Equal(new PreferencesResponse(null, null, false), profile.Preferences);
    }

    [Fact]
    public async Task Kimliksiz_istek_401()
    {
        using var http = fixture.Factory.CreateClient();
        using var response = await http.PatchAsync(new Uri("/v1/me/preferences", UriKind.Relative), new StringContent("{\"language\":\"tr\"}", System.Text.Encoding.UTF8, "application/json"), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
