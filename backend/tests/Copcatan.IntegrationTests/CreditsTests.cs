using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Endpoints;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>F6.1 mesaj hakkı (ADR-038): hoş geldin, paket doğrulama, birikim, tüketim/iade, RTDN void, kara liste, cihaz borcu.</summary>
public sealed class CreditsTests(SqlServerFixture fixture)
{
    private static readonly AnalyzeRequestHeader Tr = new("tr", false, null, null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakePlayDeveloperApi Play => fixture.Factory.Services.GetRequiredService<FakePlayDeveloperApi>();

    private async Task<(HttpClient Http, string Access, Guid UserId, string DeviceId)> UserAsync(string? deviceId = null)
    {
        var http = fixture.Factory.CreateClient();
        var device = deviceId ?? AuthClient.NewDeviceId();
        var tokens = await new AuthClient(http).SignInAsync(AuthClient.NewSubject(), device, Ct);
        return (http, tokens.AccessToken, tokens.UserId, device);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient http, string access, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return await http.SendAsync(request, Ct);
    }

    private static async Task<CreditStatusResponse> StatusAsync(HttpClient http, string access)
    {
        using var response = await new AuthClient(http).SendAuthorizedAsync(HttpMethod.Get, "/v1/credits/me", access, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthClient.ReadAsync<CreditStatusResponse>(response, Ct);
    }

    private static Task<HttpResponseMessage> BuyAsync(HttpClient http, string access, string token, string productId = "credits_50") =>
        PostAsync(http, access, "/v1/credits/purchases", new { productId, purchaseToken = token });

    private static async Task<HttpResponseMessage> VoidAsync(HttpClient http, string? push, string messageId, string purchaseToken)
    {
        var data = new { version = "1.0", packageName = "ai.copcatan.app", eventTimeMillis = "1795000000000", voidedPurchaseNotification = new { purchaseToken, orderId = "GPA.1", productType = 2, refundType = 1 } };
        var body = new
        {
            message = new { data = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(data)), messageId, publishTime = "2026-11-27T10:00:00Z" },
            subscription = "projects/copcatan/subscriptions/rtdn",
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/v1/play/rtdn", UriKind.Relative)) { Content = JsonContent.Create(body) };
        if (push is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", push);
        }

        return await http.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Ilk_giriste_10_hak_bir_kez_ayni_cihazda_ikinci_hesaba_verilmez()
    {
        var (http, access, _, device) = await UserAsync();
        var status = await StatusAsync(http, access);
        Assert.Equal(10, status.Balance);
        Assert.False(status.Unlimited);
        Assert.Equal(["credits_50", "credits_150", "credits_500", "credits_1000"], status.Packages.Select(p => p.ProductId));
        Assert.Equal<int>([50, 150, 500, 1000], status.Packages.Select(p => p.Credits));
        Assert.Equal(1, status.Costs.Analyze);
        Assert.Equal(3, status.Costs.FreeRefinesPerAnalysis);
        Assert.Equal([1, 2, 3], status.Costs.ProfileTiers.Select(t => t.Cost));

        // Aynı hesap tekrar giriş: hak tekrar verilmez.
        var again = await new AuthClient(http).SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);
        var (sameDeviceHttp, sameDeviceAccess, _, _) = await UserAsync(device);

        Assert.Equal(10, (await StatusAsync(http, again.AccessToken)).Balance);
        Assert.Equal(0, (await StatusAsync(sameDeviceHttp, sameDeviceAccess)).Balance);
    }

    [Fact]
    public async Task Ayni_telefonda_sifirlama_ve_yeni_google_hesabi_hos_geldin_hakki_almaz()
    {
        // Uygulama silinip yeniden kurulunca kurulum kimliği değişir, Android ID aynı kalır (ADR-061).
        var androidId = AuthClient.SignalFor(Guid.NewGuid().ToString("N"));
        var first = fixture.Factory.CreateClient();
        var firstTokens = await new AuthClient(first).SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct, deviceSignal: androidId);
        Assert.Equal(10, (await StatusAsync(first, firstTokens.AccessToken)).Balance);

        var reinstall = fixture.Factory.CreateClient();
        var second = await new AuthClient(reinstall).SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct, deviceSignal: androidId);
        Assert.Equal(0, (await StatusAsync(reinstall, second.AccessToken)).Balance);
    }

    [Fact]
    public async Task Android_id_gondermeyen_istemciye_hos_geldin_hakki_verilmez()
    {
        var http = fixture.Factory.CreateClient();
        var tokens = await new AuthClient(http).SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct, deviceSignal: string.Empty);
        Assert.Equal(0, (await StatusAsync(http, tokens.AccessToken)).Balance);
    }

    [Fact]
    public async Task Paket_dogrulanir_birikir_ayni_token_iki_kez_kredi_vermez_consume_edilir()
    {
        var (http, access, userId, _) = await UserAsync();
        var first = FakePlayDeveloperApi.NewToken();
        var second = FakePlayDeveloperApi.NewToken();
        Play.Set(first, FakePlayDeveloperApi.Purchase(userId));
        Play.Set(second, FakePlayDeveloperApi.Purchase(userId));

        using (var r = await BuyAsync(http, access, first))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal(60, (await AuthClient.ReadAsync<CreditStatusResponse>(r, Ct)).Balance);
        }

        using (var dup = await BuyAsync(http, access, first))
        {
            Assert.Equal(60, (await AuthClient.ReadAsync<CreditStatusResponse>(dup, Ct)).Balance);
        }

        Assert.True(Play.IsConsumed(first));

        // 20 kullanıldı varsayalım: defterde tüketim; sonra 50 daha → 60 - 20 + 50 = 90.
        await fixture.Factory.Services.GetRequiredService<ICreditWallet>().TryReserveAsync(userId, 20, $"t:{Guid.NewGuid():N}", Ct);
        using (var r = await BuyAsync(http, access, second))
        {
            Assert.Equal(90, (await AuthClient.ReadAsync<CreditStatusResponse>(r, Ct)).Balance);
        }

        using var ledger = await new AuthClient(http).SendAuthorizedAsync(HttpMethod.Get, "/v1/credits/ledger", access, Ct);
        var entries = await AuthClient.ReadAsync<List<LedgerEntryResponse>>(ledger, Ct);
        Assert.Equal(["purchase", "consume", "purchase", "welcome"], entries.Select(e => e.Kind));
        Assert.Equal(90, entries.Sum(e => e.Delta));
    }

    [Fact]
    public async Task Sahte_bekleyen_bilinmeyen_ve_baska_hesabin_tokeni_reddedilir()
    {
        var (http, access, userId, _) = await UserAsync();
        var (otherHttp, otherAccess, otherId, _) = await UserAsync();
        var pending = FakePlayDeveloperApi.NewToken();
        var foreign = FakePlayDeveloperApi.NewToken();
        var owned = FakePlayDeveloperApi.NewToken();
        Play.Set(pending, FakePlayDeveloperApi.Purchase(userId, PlayProductState.Pending));
        Play.Set(foreign, FakePlayDeveloperApi.Purchase(otherId));
        Play.Set(owned, FakePlayDeveloperApi.Purchase(userId, accountId: null));

        using var fake = await BuyAsync(http, access, FakePlayDeveloperApi.NewToken());
        using var wait = await BuyAsync(http, access, pending);
        using var unknown = await BuyAsync(http, access, owned, "credits_9999");
        using var mismatch = await BuyAsync(http, access, foreign);
        using var ok = await BuyAsync(http, access, owned);
        using var stolen = await BuyAsync(otherHttp, otherAccess, owned);

        Assert.Equal(BillingErrors.InvalidPurchase, await AuthClient.ProblemCodeAsync(fake, Ct));
        Assert.Equal(BillingErrors.PurchasePending, await AuthClient.ProblemCodeAsync(wait, Ct));
        Assert.Equal(BillingErrors.UnknownProduct, await AuthClient.ProblemCodeAsync(unknown, Ct));
        Assert.Equal(BillingErrors.AccountMismatch, await AuthClient.ProblemCodeAsync(mismatch, Ct));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(BillingErrors.OwnedByOther, await AuthClient.ProblemCodeAsync(stolen, Ct));
        Assert.Equal(10, (await StatusAsync(otherHttp, otherAccess)).Balance);
    }

    [Fact]
    public async Task Play_ulasilamazsa_503_consume_arka_planda_tamamlanir()
    {
        var (http, access, userId, _) = await UserAsync();
        var token = FakePlayDeveloperApi.NewToken();
        Play.Set(token, FakePlayDeveloperApi.Purchase(userId));

        Play.Unavailable = true;
        try
        {
            using var down = await BuyAsync(http, access, token);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        }
        finally
        {
            Play.Unavailable = false;
        }

        Play.ConsumeUnavailable = true;
        try
        {
            using var ok = await BuyAsync(http, access, token);
            Assert.Equal(60, (await AuthClient.ReadAsync<CreditStatusResponse>(ok, Ct)).Balance);
            Assert.False(Play.IsConsumed(token));
        }
        finally
        {
            Play.ConsumeUnavailable = false;
        }

        using var scope = fixture.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PurchaseService>().ConsumePendingAsync(500, Ct);
        Assert.True(Play.IsConsumed(token));
    }

    [Fact]
    public async Task Analiz_1_hak_duser_basarisiz_ve_18_alti_dusmez_ilk_3_ton_duzeltme_ucretsiz()
    {
        var client = await SuggestionsClient.CreateAsync(fixture.Factory, Ct, premium: false);
        await fixture.Factory.Services.GetRequiredService<CreditWallet>().ApplyAsync(client.UserId, CreditEntryKind.Purchase, 5, $"t:{Guid.NewGuid():N}", Ct);

        var (down, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png("MODE=down"), Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        var (minor, _) = await client.AnalyzeAsync<AnalyzeResponse>(new AnalyzeRequestHeader("tr", false, 16, null), SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, minor.StatusCode);
        Assert.Equal(5, await client.BalanceAsync(Ct));

        var (ok, analysis) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(4, await client.BalanceAsync(Ct));

        var token = analysis!.ContextToken;
        var card = analysis.Suggestions[0];
        for (var i = 0; i < 4; i++)
        {
            var (refine, body) = await client.RefineAsync<RefineResponse>(
                new { ContextToken = token, SuggestionId = card.Id, CurrentText = analysis.Suggestions[0].Text, Action = "regenerate" }, Ct);
            Assert.Equal(HttpStatusCode.OK, refine.StatusCode);
            token = body!.ContextToken;
            card = body.Suggestion ?? card;
        }

        Assert.Equal(3, await client.BalanceAsync(Ct));
    }

    [Fact]
    public async Task Esz_zamanli_tuketim_bakiyeyi_asmaz()
    {
        var (_, _, userId, _) = await UserAsync();
        var wallet = fixture.Factory.Services.GetRequiredService<ICreditWallet>();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => wallet.TryReserveAsync(userId, 1, $"c:{Guid.NewGuid():N}", Ct)));

        Assert.Equal(10, results.Count(r => r.Allowed));
        Assert.Equal(0, await wallet.GetBalanceAsync(userId, Ct));
        await wallet.RefundAsync(results.First(r => r.Allowed), Ct);
        await wallet.RefundAsync(results.First(r => r.Allowed), Ct);
        Assert.Equal(1, await wallet.GetBalanceAsync(userId, Ct));
    }

    [Fact]
    public async Task Rtdn_imzasiz_reddedilir()
    {
        var http = fixture.Factory.CreateClient();
        using var none = await VoidAsync(http, null, $"m-{Guid.NewGuid():N}", FakePlayDeveloperApi.NewToken());
        using var wrong = await VoidAsync(http, TestPubSubKeyProvider.PushToken(email: "attacker@evil.test"), $"m-{Guid.NewGuid():N}", FakePlayDeveloperApi.NewToken());

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }

    [Fact]
    public async Task Iade_bakiyeyi_dusurur_cihaz_kara_listeye_girer_yeni_hesap_borcla_baslar()
    {
        var (http, access, userId, device) = await UserAsync();
        var token = FakePlayDeveloperApi.NewToken();
        Play.Set(token, FakePlayDeveloperApi.Purchase(userId));
        (await BuyAsync(http, access, token)).Dispose();
        var wallet = fixture.Factory.Services.GetRequiredService<ICreditWallet>();
        Assert.True((await wallet.TryReserveAsync(userId, 60, $"t:{Guid.NewGuid():N}", Ct)).Allowed);

        var messageId = $"m-{Guid.NewGuid():N}";
        using (var voided = await VoidAsync(http, TestPubSubKeyProvider.PushToken(), messageId, token))
        {
            Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        }

        // Tekrar teslim: ikinci kez düşmez.
        (await VoidAsync(http, TestPubSubKeyProvider.PushToken(), messageId, token)).Dispose();
        (await VoidAsync(http, TestPubSubKeyProvider.PushToken(), $"m-{Guid.NewGuid():N}", token)).Dispose();
        Assert.Equal(-50, (await StatusAsync(http, access)).Balance);

        // Outbox (ADR-057): tekrar teslim yeni satır açmaz; satır ve bildirim işlendi, yükte ham token yok.
        using (var outboxScope = fixture.Factory.Services.CreateScope())
        {
            var sdb = outboxScope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            var rows = await sdb.OutboxMessages.AsNoTracking().Where(m => m.Payload.Contains(messageId)).ToListAsync(Ct);
            var row = Assert.Single(rows);
            Assert.NotNull(row.ProcessedAt);
            Assert.DoesNotContain(token, row.Payload, StringComparison.Ordinal);
            Assert.NotNull((await sdb.PurchaseEvents.AsNoTracking().SingleAsync(e => e.MessageId == messageId, Ct)).ProcessedAt);
        }

        // Aynı cihazda yeni Google hesabı: hoş geldin hakkı yok, -50 ile başlar; üretim 402.
        var (newHttp, newAccess, _, _) = await UserAsync(device);
        Assert.Equal(-50, (await StatusAsync(newHttp, newAccess)).Balance);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
        var blocks = await db.CreditBlocks.AsNoTracking().ToListAsync(Ct);
        Assert.Contains(blocks, b => b.Kind == CreditBlockKind.Device && b.Debt == 50);
        Assert.Contains(blocks, b => b.Kind == CreditBlockKind.Account && b.Debt == 50);

        // Yönetici komutu: listeler ve kaldırır; kaldırılan cihazda açılan yeni hesap borçsuz başlar (hoş geldin zaten kullanıldı).
        var deviceBlock = blocks.First(b => b.Kind == CreditBlockKind.Device && b.Debt == 50);
        using var output = new StringWriter();
        Assert.Equal(0, await CreditAdminCommand.RunAsync(fixture.Factory.Services, [CreditAdminCommand.ListVerb], output, Ct));
        Assert.Contains(Convert.ToHexStringLower(deviceBlock.Index), output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await CreditAdminCommand.RunAsync(
            fixture.Factory.Services, [CreditAdminCommand.UnblockVerb, Convert.ToHexStringLower(deviceBlock.Index)], output, Ct));
        var (freshHttp, freshAccess, _, _) = await UserAsync(device);
        Assert.Equal(0, (await StatusAsync(freshHttp, freshAccess)).Balance);
    }
}
