using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Endpoints;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>F6: satın alma doğrulama, RTDN (imza, idempotent, yaşam döngüsü), acknowledge, plan kotası (§7, §13, ADR-035, ADR-037).</summary>
public sealed class SubscriptionsTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakePlayDeveloperApi Play(ApiFactory? factory = null) => (factory ?? fixture.Factory).Services.GetRequiredService<FakePlayDeveloperApi>();

    private async Task<(HttpClient Http, string Access, Guid UserId)> UserAsync(ApiFactory? factory = null)
    {
        var http = (factory ?? fixture.Factory).CreateClient();
        var tokens = await new AuthClient(http).SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);
        return (http, tokens.AccessToken, tokens.UserId);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient http, string access, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return await http.SendAsync(request, Ct);
    }

    private static async Task<SubscriptionStatusResponse> StatusAsync(HttpClient http, string access)
    {
        using var response = await new AuthClient(http).SendAuthorizedAsync(HttpMethod.Get, "/v1/subscriptions/me", access, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthClient.ReadAsync<SubscriptionStatusResponse>(response, Ct);
    }

    private static Task<HttpResponseMessage> VerifyAsync(HttpClient http, string access, string token) =>
        PostAsync(http, access, "/v1/subscriptions/verify", new { purchaseToken = token });

    private static async Task<HttpResponseMessage> RtdnAsync(HttpClient http, string? token, string messageId, int type, string purchaseToken, bool voided = false)
    {
        object data = voided
            ? new { version = "1.0", packageName = "ai.copcatan.app", eventTimeMillis = "1795000000000", voidedPurchaseNotification = new { purchaseToken, orderId = "GPA.1", productType = 1, refundType = 1 } }
            : new { version = "1.0", packageName = "ai.copcatan.app", eventTimeMillis = "1795000000000", subscriptionNotification = new { version = "1.0", notificationType = type, purchaseToken } };
        var push = new
        {
            message = new { data = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(data)), messageId, publishTime = "2026-11-27T10:00:00Z" },
            subscription = "projects/copcatan/subscriptions/rtdn",
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/v1/play/rtdn", UriKind.Relative)) { Content = JsonContent.Create(push) };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await http.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Deneme_dogrulanir_onaylanir_token_sifreli_saklanir()
    {
        var (http, access, userId) = await UserAsync();
        Assert.Equal("none", (await StatusAsync(http, access)).Status);
        var token = FakePlayDeveloperApi.NewToken();
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, basePlan: "weekly", trial: true));

        using var response = await VerifyAsync(http, access, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await AuthClient.ReadAsync<SubscriptionStatusResponse>(response, Ct);
        Assert.Equal("trial", status.Status);
        Assert.True(status.Entitled);
        Assert.Equal("weekly", status.Plan);
        Assert.Equal(new QuotaResponse(15, 15, status.ExpiresAt, true), status.Quota);
        Assert.Equal(PurchaseTokens.AccountId(userId), status.ObfuscatedAccountId);
        Assert.True(Play().IsAcknowledged(token));

        using var scope = fixture.Factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>().Subscriptions.SingleAsync(s => s.UserId == userId, Ct);
        Assert.NotNull(stored.AcknowledgedAt);
        Assert.DoesNotContain(token, Encoding.UTF8.GetString(stored.PurchaseTokenCiphertext), StringComparison.Ordinal);
        Assert.Equal(PurchaseTokens.Hash(token), stored.PurchaseTokenHash);
    }

    [Fact]
    public async Task Yerel_allow_all_kipinde_durum_entitled_doner()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, settings: new Dictionary<string, string>
        {
            ["Entitlements:Mode"] = "AllowAll",
        });
        var (http, access, _) = await UserAsync(factory);

        var status = await StatusAsync(http, access);

        Assert.Equal("none", status.Status);
        Assert.True(status.Entitled);
        Assert.Null(status.Quota);
    }

    [Fact]
    public async Task Sahte_bekleyen_ve_bilinmeyen_plan_reddedilir()
    {
        var (http, access, userId) = await UserAsync();
        var pending = FakePlayDeveloperApi.NewToken();
        var unknownPlan = FakePlayDeveloperApi.NewToken();
        var otherProduct = FakePlayDeveloperApi.NewToken();
        Play().Set(pending, FakePlayDeveloperApi.Purchase(userId, PlaySubscriptionState.Pending));
        Play().Set(unknownPlan, FakePlayDeveloperApi.Purchase(userId, basePlan: "daily"));
        Play().Set(otherProduct, FakePlayDeveloperApi.Purchase(userId, productId: "other"));

        using var fake = await VerifyAsync(http, access, FakePlayDeveloperApi.NewToken());
        using var malformed = await VerifyAsync(http, access, "bad token");
        using var waiting = await VerifyAsync(http, access, pending);
        using var plan = await VerifyAsync(http, access, unknownPlan);
        using var product = await VerifyAsync(http, access, otherProduct);

        Assert.Equal(BillingErrors.InvalidPurchase, await AuthClient.ProblemCodeAsync(fake, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(BillingErrors.PurchasePending, await AuthClient.ProblemCodeAsync(waiting, Ct));
        Assert.Equal(BillingErrors.UnknownPlan, await AuthClient.ProblemCodeAsync(plan, Ct));
        Assert.Equal(BillingErrors.InvalidPurchase, await AuthClient.ProblemCodeAsync(product, Ct));
        Assert.False((await StatusAsync(http, access)).Entitled);
    }

    [Fact]
    public async Task Baska_hesabin_tokeni_kullanilamaz()
    {
        var (http, access, userId) = await UserAsync();
        var (otherHttp, otherAccess, otherId) = await UserAsync();
        var token = FakePlayDeveloperApi.NewToken();
        var foreign = FakePlayDeveloperApi.NewToken();
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, accountId: null));
        Play().Set(foreign, FakePlayDeveloperApi.Purchase(otherId));

        using var first = await VerifyAsync(http, access, token);
        using var stolen = await VerifyAsync(otherHttp, otherAccess, token);
        using var mismatch = await VerifyAsync(http, access, foreign);
        using var again = await VerifyAsync(http, access, token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stolen.StatusCode);
        Assert.Equal(BillingErrors.OwnedByOther, await AuthClient.ProblemCodeAsync(stolen, Ct));
        Assert.Equal(HttpStatusCode.Forbidden, mismatch.StatusCode);
        Assert.Equal(BillingErrors.AccountMismatch, await AuthClient.ProblemCodeAsync(mismatch, Ct));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.False((await StatusAsync(otherHttp, otherAccess)).Entitled);
    }

    [Fact]
    public async Task Play_ulasilamazsa_503_onay_arka_planda_tamamlanir()
    {
        var (http, access, userId) = await UserAsync();
        var token = FakePlayDeveloperApi.NewToken();
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, basePlan: "yearly"));

        Play().Unavailable = true;
        try
        {
            using var down = await VerifyAsync(http, access, token);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
            Assert.NotNull(down.Headers.RetryAfter);
        }
        finally
        {
            Play().Unavailable = false;
        }

        Play().AcknowledgeUnavailable = true;
        try
        {
            using var ok = await VerifyAsync(http, access, token);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.False(Play().IsAcknowledged(token));
        }
        finally
        {
            Play().AcknowledgeUnavailable = false;
        }

        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SubscriptionService>().AcknowledgePendingAsync(500, Ct);

        Assert.True(Play().IsAcknowledged(token));
        var stored = await scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>().Subscriptions.AsNoTracking().SingleAsync(s => s.UserId == userId, Ct);
        Assert.NotNull(stored.AcknowledgedAt);
    }

    [Fact]
    public async Task Rtdn_imzasiz_veya_yanlis_hesapla_reddedilir()
    {
        var http = fixture.Factory.CreateClient();
        var token = FakePlayDeveloperApi.NewToken();

        using var none = await RtdnAsync(http, null, $"m-{Guid.NewGuid():N}", 2, token);
        using var wrongEmail = await RtdnAsync(http, TestPubSubKeyProvider.PushToken(email: "attacker@evil.test"), $"m-{Guid.NewGuid():N}", 2, token);
        using var wrongAudience = await RtdnAsync(http, TestPubSubKeyProvider.PushToken(audience: "https://evil.test"), $"m-{Guid.NewGuid():N}", 2, token);
        using var userToken = await RtdnAsync(http, TestGoogle.IdToken("x", null), $"m-{Guid.NewGuid():N}", 2, token);

        Assert.All(new[] { none, wrongEmail, wrongAudience, userToken }, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }

    [Fact]
    public async Task Rtdn_yasam_dongusu_deneme_aktif_iptal_bitis_yeniden_abonelik_idempotent()
    {
        var (http, access, userId) = await UserAsync();
        var push = TestPubSubKeyProvider.PushToken();
        var token = FakePlayDeveloperApi.NewToken();
        var start = DateTimeOffset.UtcNow.AddDays(-8);
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, basePlan: "weekly", trial: true, start: start, expiry: DateTimeOffset.UtcNow.AddDays(1)));
        using (var verified = await VerifyAsync(http, access, token))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        var trialPool = (await StatusAsync(http, access)).Quota!;

        // Yenileme (SUBSCRIPTION_RENEWED = 2): deneme bitti, ücretli dönem.
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, basePlan: "weekly", start: start, expiry: DateTimeOffset.UtcNow.AddDays(7)));
        var renewed = $"m-{Guid.NewGuid():N}";
        using (var r = await RtdnAsync(http, push, renewed, 2, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        }

        var active = await StatusAsync(http, access);
        Assert.Equal("active", active.Status);
        Assert.Equal(new QuotaResponse(40, 40, active.Quota!.PeriodEndsAt, false), active.Quota);
        Assert.NotEqual(trialPool.PeriodEndsAt, active.Quota.PeriodEndsAt);

        // Aynı mesaj tekrar: Play'e gidilmez.
        var calls = Play().GetCalls;
        using (var dup = await RtdnAsync(http, push, renewed, 2, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, dup.StatusCode);
        }

        Assert.Equal(calls, Play().GetCalls);

        // İptal (3): süre sonuna kadar yetki sürer, otomatik yenileme kapalı.
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, PlaySubscriptionState.Canceled, "weekly", start: start, expiry: DateTimeOffset.UtcNow.AddDays(7), autoRenewing: false));
        (await RtdnAsync(http, push, $"m-{Guid.NewGuid():N}", 3, token)).Dispose();
        var canceled = await StatusAsync(http, access);
        Assert.Equal("canceled", canceled.Status);
        Assert.True(canceled.Entitled);
        Assert.False(canceled.AutoRenewing);

        // Süresi doldu (13).
        Play().Set(token, FakePlayDeveloperApi.Purchase(userId, PlaySubscriptionState.Expired, "weekly", start: start, expiry: DateTimeOffset.UtcNow.AddMinutes(-1), autoRenewing: false));
        (await RtdnAsync(http, push, $"m-{Guid.NewGuid():N}", 13, token)).Dispose();
        var expired = await StatusAsync(http, access);
        Assert.Equal("expired", expired.Status);
        Assert.False(expired.Entitled);

        // Yeniden abonelik: yeni token, yıllık plan.
        var again = FakePlayDeveloperApi.NewToken();
        Play().Set(again, FakePlayDeveloperApi.Purchase(userId, basePlan: "yearly", expiry: DateTimeOffset.UtcNow.AddYears(1)));
        using (var resubscribed = await PostAsync(http, access, "/v1/subscriptions/restore", new { purchaseTokens = new[] { again, token } }))
        {
            Assert.Equal(HttpStatusCode.OK, resubscribed.StatusCode);
            var status = await AuthClient.ReadAsync<SubscriptionStatusResponse>(resubscribed, Ct);
            Assert.Equal("active", status.Status);
            Assert.Equal("yearly", status.Plan);
            Assert.Equal(1100, status.Quota!.Limit);
        }
    }

    [Fact]
    public async Task Rtdn_bagli_olmayan_token_ve_test_bildirimi_204()
    {
        var http = fixture.Factory.CreateClient();
        using var unknown = await RtdnAsync(http, TestPubSubKeyProvider.PushToken(), $"m-{Guid.NewGuid():N}", 4, FakePlayDeveloperApi.NewToken());

        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
    }

    [Fact]
    public async Task Iade_yetkiyi_hemen_bitirir_oneri_403()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct, premium: false);
        var token = FakePlayDeveloperApi.NewToken();
        Play().Set(token, FakePlayDeveloperApi.Purchase(client.UserId, basePlan: "monthly"));
        (await VerifyAsync(client.Http, client.AccessToken, token)).Dispose();
        var tr = new AnalyzeRequestHeader("tr", false, null, null);
        var (ok, _) = await client.AnalyzeAsync<AnalyzeResponse>(tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using (var voided = await RtdnAsync(client.Http, TestPubSubKeyProvider.PushToken(), $"m-{Guid.NewGuid():N}", 0, token, voided: true))
        {
            Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        }

        // Play sonradan aktif dese bile iade kesindir.
        (await VerifyAsync(client.Http, client.AccessToken, token)).Dispose();
        Assert.Equal("revoked", (await StatusAsync(client.Http, client.AccessToken)).Status);
        var (denied, _) = await client.AnalyzeAsync<AnalyzeResponse>(tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Plan_degisikligi_eski_aboneligi_kapatir()
    {
        var (http, access, userId) = await UserAsync();
        var weekly = FakePlayDeveloperApi.NewToken();
        var yearly = FakePlayDeveloperApi.NewToken();
        Play().Set(weekly, FakePlayDeveloperApi.Purchase(userId, basePlan: "weekly", expiry: DateTimeOffset.UtcNow.AddDays(5)));
        Play().Set(yearly, FakePlayDeveloperApi.Purchase(userId, basePlan: "yearly", expiry: DateTimeOffset.UtcNow.AddYears(1), linkedToken: weekly));

        (await VerifyAsync(http, access, weekly)).Dispose();
        using var upgraded = await VerifyAsync(http, access, yearly);

        Assert.Equal("yearly", (await AuthClient.ReadAsync<SubscriptionStatusResponse>(upgraded, Ct)).Plan);
        using var scope = fixture.Factory.Services.CreateScope();
        var subs = await scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>().Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId).ToListAsync(Ct);
        Assert.Equal(SubscriptionState.Expired, subs.Single(s => s.BasePlanId == "weekly").State);
    }

    [Fact]
    public async Task Plan_havuzu_dolunca_429_plan_quota_exceeded_basarisiz_uretim_iade()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, settings: new Dictionary<string, string>
        {
            ["Subscriptions:Trial:AnalysisLimit"] = "1",
        });
        var client = await SuggestionsClient.CreateAsync(factory, Ct);
        var tr = new AnalyzeRequestHeader("tr", false, null, null);

        var (down, _) = await client.AnalyzeAsync<AnalyzeResponse>(tr, SuggestionsClient.Png("MODE=down"), Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);

        var (first, analysis) = await client.AnalyzeAsync<AnalyzeResponse>(tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var (second, _) = await client.AnalyzeAsync<AnalyzeResponse>(tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal(SuggestionErrors.PlanQuotaExceeded, await AuthClient.ProblemCodeAsync(second, Ct));
        Assert.True(second.Headers.RetryAfter?.Delta > TimeSpan.FromDays(1));

        var (refine, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = analysis!.ContextToken, SuggestionId = analysis.Suggestions[0].Id, CurrentText = analysis.Suggestions[0].Text, Action = "regenerate" }, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, refine.StatusCode);

        var status = await StatusAsync(client.Http, client.AccessToken);
        Assert.Equal(1, status.Quota!.Limit);
        Assert.Equal(0, status.Quota.Remaining);
    }

    [Fact]
    public async Task Plan_havuzu_eszamanli_isteklerde_asilmaz()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct);
        var quota = fixture.Factory.Services.GetRequiredService<Copcatan.BuildingBlocks.Usage.IUsageQuota>();
        var entitlement = new Copcatan.BuildingBlocks.Entitlements.Entitlement(true, "weekly", false, $"test:{Guid.NewGuid():N}", 5, DateTimeOffset.UtcNow.AddDays(7));

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            quota.TryReserveAsync(client.UserId, Copcatan.BuildingBlocks.Usage.UsageKind.Analysis, entitlement, Ct)));

        Assert.Equal(5, results.Count(r => r.Allowed));
        Assert.Equal(20, await quota.GetPoolUnitsAsync(entitlement.PoolId!, Ct));
        await quota.RefundAsync(results.First(r => r.Allowed), Ct);
        Assert.Equal(16, await quota.GetPoolUnitsAsync(entitlement.PoolId!, Ct));
    }
}
