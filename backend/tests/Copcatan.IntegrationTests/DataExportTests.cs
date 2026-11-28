using System.Net;
using System.Text.Json;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>Veri dışa aktarma (§8, ADR-050): her modül kendi verisini verir; sır, token ve blind index sızmaz.</summary>
public sealed class DataExportTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tum_moduller_kullanicinin_verisini_verir_sir_ve_ozet_yok()
    {
        var auth = new AuthClient(fixture.Factory.CreateClient());
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await auth.SignInAsync(AuthClient.NewSubject(), deviceId, Ct, email: "disari@example.com");
        await auth.GrantConsentsAsync(tokens.AccessToken, Ct);
        const string text = "dışa aktarılacak bildirim metni";
        (await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/feedback", new { tone = "mesafeli", helpful = true }, tokens.AccessToken, Ct)).Dispose();
        (await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/reports", new { tone = "flortoz", text, reason = "other" }, tokens.AccessToken, Ct)).Dispose();
        (await auth.SendAuthorizedAsync(HttpMethod.Delete, "/v1/me/consents/ai_processing", tokens.AccessToken, Ct)).Dispose();

        // Başka bir kullanıcının verisi belgeye girmez.
        var other = await auth.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct, email: "baskasi@example.com");
        (await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/feedback", new { tone = "curetkar", helpful = false }, other.AccessToken, Ct)).Dispose();

        using var response = await auth.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/export", tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var raw = await response.Content.ReadAsStringAsync(Ct);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        Assert.Equal(tokens.UserId, root.GetProperty("userId").GetGuid());
        var sections = root.GetProperty("sections");
        Assert.Equal(
            ["consents", "credits", "identity", "suggestions", "usage"],
            sections.EnumerateObject().Select(p => p.Name).ToArray());

        var identity = sections.GetProperty("identity");
        Assert.Equal("disari@example.com", identity.GetProperty("email").GetString());
        Assert.Equal(1, identity.GetProperty("devices").GetArrayLength());
        Assert.True(identity.GetProperty("adultConfirmedAt").ValueKind is JsonValueKind.String);

        var credits = sections.GetProperty("credits");
        Assert.Equal(10, credits.GetProperty("balance").GetInt32());
        Assert.Equal("welcome", credits.GetProperty("ledger")[0].GetProperty("kind").GetString());

        var consents = sections.GetProperty("consents").EnumerateArray().ToList();
        Assert.Equal(3, consents.Count);
        Assert.Single(consents, c => c.GetProperty("type").GetString() == "ai_processing" && c.GetProperty("withdrawnAt").ValueKind is JsonValueKind.String);

        var suggestions = sections.GetProperty("suggestions");
        var feedback = Assert.Single(suggestions.GetProperty("feedback").EnumerateArray());
        Assert.Equal("mesafeli", feedback.GetProperty("tone").GetString());
        var report = Assert.Single(suggestions.GetProperty("reports").EnumerateArray());
        Assert.Equal(text, report.GetProperty("text").GetString());
        Assert.Equal("other", report.GetProperty("reason").GetString());

        Assert.True(sections.GetProperty("usage").TryGetProperty("daily", out _));

        // Sır, token, özet, blind index ve ham cihaz tanımlayıcısı belgede yok.
        Assert.DoesNotContain(tokens.RefreshToken, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.AccessToken, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(deviceId, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("baskasi@example.com", raw, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "ciphertext", "blindindex", "hash", "subjectindex", "deviceindex", "\"reference\"", "keyversion", "\"identifier" })
        {
            Assert.DoesNotContain(forbidden, raw, StringComparison.OrdinalIgnoreCase);
        }

        using var scope = fixture.Factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().AuditLogs.AsNoTracking()
            .AnyAsync(a => a.UserId == tokens.UserId && a.EventType == AuditEventTypes.DataExported, Ct));
    }

    [Fact]
    public async Task Saatte_uc_istekten_sonra_429_anonim_401_silme_talebinde_404()
    {
        var auth = new AuthClient(fixture.Factory.CreateClient());
        var tokens = await auth.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        for (var i = 0; i < 3; i++)
        {
            using var ok = await auth.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/export", tokens.AccessToken, Ct);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using var limited = await auth.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/export", tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        using var anonymous = await fixture.Factory.CreateClient().GetAsync(new Uri("/v1/me/export", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var deleting = await auth.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);
        (await auth.SendAuthorizedAsync(HttpMethod.Delete, "/v1/me", deleting.AccessToken, Ct)).Dispose();
        using var gone = await auth.SendAuthorizedAsync(HttpMethod.Get, "/v1/me/export", deleting.AccessToken, Ct);
        Assert.True(gone.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized);
    }
}
