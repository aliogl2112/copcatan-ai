using System.Net;
using System.Net.Http.Json;
using Copcatan.Consent.Infrastructure.Endpoints;
using Copcatan.Suggestions.Infrastructure.Endpoints;

namespace Copcatan.IntegrationTests;

/// <summary>KVKK açık rıza (§8, ADR-048): öneri uçları güncel sürümlü üç rızayı ister, geri çekme anında etkilidir.</summary>
public sealed class ConsentTests(SqlServerFixture fixture)
{
    private static readonly AnalyzeRequestHeader Tr = new("tr", false, null, null);
    private static readonly string[] ScreenOnly = ["screen_capture"];
    private static readonly string[] AiOnly = ["ai_processing"];
    private static readonly string[] Unknown = ["marketing"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Riza_olmadan_oneri_403_verilince_calisir_geri_cekilince_yine_403()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct, consent: false);
        var auth = new AuthClient(client.Http);
        var before = await client.BalanceAsync(Ct);

        var (blocked, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("consent_required", await AuthClient.ProblemCodeAsync(blocked, Ct));
        var (profileBlocked, _) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", null), SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, profileBlocked.StatusCode);

        using var partial = await auth.SendJsonAsync(HttpMethod.Post, "/v1/me/consents", new { version = "capture-2026-11", types = ScreenOnly }, client.AccessToken, Ct);
        var partialBody = await partial.Content.ReadFromJsonAsync<ConsentsResponse>(Ct);
        Assert.False(partialBody!.Complete);
        var (stillBlocked, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, stillBlocked.StatusCode);

        using var oldText = await auth.SendJsonAsync(HttpMethod.Post, "/v1/me/consents", new { version = "capture-2020-01", types = AiOnly }, client.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.Conflict, oldText.StatusCode);
        using var unknown = await auth.SendJsonAsync(HttpMethod.Post, "/v1/me/consents", new { version = "capture-2026-11", types = Unknown }, client.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        await auth.GrantConsentsAsync(client.AccessToken, Ct);
        await auth.GrantConsentsAsync(client.AccessToken, Ct); // idempotent
        using var list = await auth.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/consents", client.AccessToken, Ct);
        var body = await list.Content.ReadFromJsonAsync<ConsentsResponse>(Ct);
        Assert.True(body!.Complete);
        Assert.Equal(3, body.Consents.Count);
        Assert.Equal(before, await client.BalanceAsync(Ct));

        var (ok, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using var withdraw = await auth.SendAuthorizedAsync(HttpMethod.Delete, "/v1/me/consents/cross_border_transfer", client.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.NoContent, withdraw.StatusCode);
        var (afterWithdraw, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, afterWithdraw.StatusCode);
    }
}
