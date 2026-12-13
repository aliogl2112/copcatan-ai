using System.Net;
using Copcatan.Suggestions.Infrastructure.Endpoints;

namespace Copcatan.IntegrationTests;

/// <summary>§4.10 profil analizi uçları (ADR-039): not çıkarımı hak düşürmez, üretim ekran kademesine göre hak düşürür.</summary>
public sealed class ProfileTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ProfileNotesHeader First = new("tr", null);

    [Fact]
    public async Task Ekran_ekle_hak_dusurmez_notlar_tokende_birikir_uret_kademe_kadar_hak_dusurur()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct);
        var before = await client.BalanceAsync(Ct);

        var (r1, n1) = await client.ProfileNotesAsync(First, SuggestionsClient.Png("ekran-1"), Ct);
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        Assert.Equal("ok", n1!.Status);
        Assert.Equal(1, n1.Screens);
        Assert.Equal(1, n1.NotesAdded);
        Assert.Equal(1, n1.Cost);
        Assert.Equal(50, n1.MaxScreens);
        Assert.StartsWith("pt1.", n1.ProfileToken, StringComparison.Ordinal);
        var raw = await r1.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("tırmanış", raw, StringComparison.Ordinal);

        var token = n1.ProfileToken;
        for (var i = 2; i <= 6; i++)
        {
            var (_, next) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", token), SuggestionsClient.Png("ekran-" + i), Ct);
            token = next!.ProfileToken;
            Assert.Equal(i, next.Screens);
        }

        Assert.Equal(before, await client.BalanceAsync(Ct));

        var (blank, unsupported) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", token), SuggestionsClient.Png("MODE=blank"), Ct);
        Assert.Equal(HttpStatusCode.OK, blank.StatusCode);
        Assert.Equal("unsupported", unsupported!.Status);
        Assert.Equal(6, unsupported.Screens);
        Assert.Equal(2, unsupported.Cost);

        var (ok, body) = await client.ProfileGenerateAsync(new { ProfileToken = token }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("ok", body!.Status);
        Assert.Equal("profile", body.DetectedMode);
        Assert.Equal(["arkadasca", "flortoz", "curetkar"], body.Suggestions.Select(s => s.Tone));
        Assert.StartsWith("ct1.", body.ContextToken, StringComparison.Ordinal);
        Assert.Equal(before - 2, await client.BalanceAsync(Ct));

        var flirty = body.Suggestions.Single(s => s.Tone == "flortoz");
        var (refined, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = body.ContextToken, SuggestionId = flirty.Id, CurrentText = flirty.Text, Action = "more_distant" }, Ct);
        Assert.Equal(HttpStatusCode.OK, refined.StatusCode);
    }

    [Fact]
    public async Task Resit_olmama_isareti_profili_kilitler_uretim_hak_dusurmez()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct);
        var (_, first) = await client.ProfileNotesAsync(First, SuggestionsClient.Png("ekran"), Ct);
        var (_, locked) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", first!.ProfileToken), SuggestionsClient.Png("MODE=minor"), Ct);
        Assert.Equal("minor_suspected", locked!.Status);
        Assert.Null(locked.Cost);
        var before = await client.BalanceAsync(Ct);

        var (_, after) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", locked.ProfileToken), SuggestionsClient.Png("ekran-2"), Ct);
        Assert.Equal("minor_suspected", after!.Status);
        var (ok, body) = await client.ProfileGenerateAsync(new { ProfileToken = locked.ProfileToken }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("minor_suspected", body!.Status);
        Assert.Empty(body.Suggestions);
        Assert.Equal(before, await client.BalanceAsync(Ct));
    }

    [Fact]
    public async Task Gecersiz_baska_hesabin_veya_bos_profil_tokeni_reddedilir_hak_yoksa_402()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct);
        var (_, notes) = await client.ProfileNotesAsync(First, SuggestionsClient.Png("ekran"), Ct);

        var other = await SuggestionsClient.CreateAsync(fixture.Factory, Ct);
        var (foreign, _) = await other.ProfileGenerateAsync(new { ProfileToken = notes!.ProfileToken }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Equal("profile_token_invalid", await AuthClient.ProblemCodeAsync(foreign, Ct));

        var (missing, _) = await client.ProfileGenerateAsync(new { ProfileToken = (string?)null }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var (blank, empty) = await client.ProfileNotesAsync(First, SuggestionsClient.Png("MODE=blank"), Ct);
        Assert.Equal("unsupported", empty!.Status);
        Assert.Null(empty.ProfileToken);

        await client.DrainCreditsAsync(Ct);
        var (poor, _) = await client.ProfileGenerateAsync(new { ProfileToken = notes.ProfileToken }, Ct);
        Assert.Equal(HttpStatusCode.PaymentRequired, poor.StatusCode);
        var (stillAdds, _) = await client.ProfileNotesAsync(new ProfileNotesHeader("tr", notes.ProfileToken), SuggestionsClient.Png("ekran-2"), Ct);
        Assert.Equal(HttpStatusCode.OK, stillAdds.StatusCode);
    }
}
