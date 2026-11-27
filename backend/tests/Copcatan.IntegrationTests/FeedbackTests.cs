using System.Net;
using System.Text;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>👍/👎 ve Bildir (§4.5, §11, ADR-049): yalnızca ton/oy ve bildirilen metin şifreli; kullanıcı silinince gider.</summary>
public sealed class FeedbackTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Oy_ve_bildirim_kaydedilir_metin_sifreli_gecersiz_istek_400()
    {
        var auth = new AuthClient(fixture.Factory.CreateClient());
        var tokens = await auth.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);
        const string text = "bu öneri çok rahatsız ediciydi işaretli metin";

        using var vote = await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/feedback", new { tone = "flortoz", helpful = false }, tokens.AccessToken, Ct);
        using var report = await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/reports", new { tone = "curetkar", text, reason = "harassment" }, tokens.AccessToken, Ct);
        using var badReason = await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/reports", new { tone = "curetkar", text, reason = "spam_xyz" }, tokens.AccessToken, Ct);
        using var tooLong = await auth.SendJsonAsync(HttpMethod.Post, "/v1/suggestions/reports", new { tone = "curetkar", text = new string('a', 501), reason = "other" }, tokens.AccessToken, Ct);
        using var anonymous = await fixture.Factory.CreateClient().PostAsync(new Uri("/v1/suggestions/reports", UriKind.Relative), new StringContent("{}", Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.NoContent, vote.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, report.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SuggestionsDbContext>();
        var feedback = await db.Feedback.AsNoTracking().SingleAsync(f => f.UserId == tokens.UserId, Ct);
        Assert.Equal(SuggestionStyle.Flirty, feedback.Style);
        Assert.False(feedback.IsHelpful);
        var saved = await db.ContentReports.AsNoTracking().SingleAsync(r => r.UserId == tokens.UserId, Ct);
        Assert.Equal(ReportReason.Harassment, saved.Reason);
        Assert.Equal("v2", saved.PromptVersion);
        Assert.DoesNotContain("rahatsız", Encoding.UTF8.GetString(saved.TextCiphertext), StringComparison.Ordinal);
        var plain = scope.ServiceProvider.GetRequiredService<IFieldEncryptor>().Decrypt(saved.TextCiphertext, saved.TextKeyVersion, "suggestions.report_text");
        Assert.Equal(text, plain);
    }
}
