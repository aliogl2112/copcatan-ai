using System.Net;

namespace Copcatan.IntegrationTests;

/// <summary>
/// Bozuk/yanlış tipte/aşırı uzun gövde hiçbir uçta 500 olmaz (ADR-058, ZAP bulgusu): problem+json <c>invalid_request</c>.
/// </summary>
public sealed class MalformedBodyTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string Long = new('a', 5000);

    public static TheoryData<string, string, string> Bozuk => new()
    {
        { "PATCH", "/v1/me/preferences", "{bad" },
        { "PATCH", "/v1/me/preferences", "[1]" },
        { "PATCH", "/v1/me/preferences", """{"detectMessageLanguage":"x"}""" },
        { "PATCH", "/v1/me/preferences", """{"language":5}""" },
        { "PATCH", "/v1/me/preferences", $$"""{"language":"{{Long}}"}""" },
        { "PATCH", "/v1/me/preferences", """{"theme":"' OR 1=1--%s%n<script>"}""" },
        { "POST", "/v1/me/consents", "{bad" },
        { "POST", "/v1/me/consents", "[1]" },
        { "POST", "/v1/me/consents", """{"version":"x","types":"screen_capture"}""" },
        { "POST", "/v1/me/consents", """{"version":7,"types":[1]}""" },
        { "POST", "/v1/me/consents", $$"""{"version":"x","types":["{{Long}}"]}""" },
        { "POST", "/v1/me/consents", """{"version":"x","types":[null]}""" },
        { "POST", "/v1/suggestions/feedback", "{bad" },
        { "POST", "/v1/suggestions/feedback", "[1]" },
        { "POST", "/v1/suggestions/feedback", """{"tone":"flortoz","helpful":"x"}""" },
        { "POST", "/v1/suggestions/feedback", """{"tone":5,"helpful":true}""" },
        { "POST", "/v1/suggestions/feedback", $$"""{"tone":"{{Long}}","helpful":true}""" },
        { "POST", "/v1/suggestions/feedback", "{}" },
        { "POST", "/v1/suggestions/reports", "{bad" },
        { "POST", "/v1/suggestions/reports", "[1]" },
        { "POST", "/v1/suggestions/reports", """{"tone":5,"text":"x","reason":"other"}""" },
        { "POST", "/v1/suggestions/reports", """{"tone":"flortoz","text":{"a":1},"reason":"other"}""" },
        { "POST", "/v1/suggestions/reports", $$"""{"tone":"flortoz","text":"{{Long}}","reason":"other"}""" },
        { "POST", "/v1/suggestions/reports", """{"tone":"flortoz","text":"x","reason":"%s%s%n' OR 1=1--"}""" },
    };

    [Theory]
    [MemberData(nameof(Bozuk))]
    public async Task Bozuk_govde_400_problem_json(string method, string path, string body)
    {
        var auth = new AuthClient(fixture.Factory.CreateClient());
        var tokens = await auth.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);

        using var response = await auth.SendRawAsync(new HttpMethod(method), path, body, tokens.AccessToken, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("invalid_request", await AuthClient.ProblemCodeAsync(response, Ct));
    }
}
