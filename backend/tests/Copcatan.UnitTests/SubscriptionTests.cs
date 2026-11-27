using Copcatan.BuildingBlocks.Usage;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure;
using Copcatan.Subscriptions.Infrastructure.Billing;

namespace Copcatan.UnitTests;

/// <summary>F6: abonelik durumu, kota dönemi (ADR-035), plan yapılandırması ve Play durum eşlemesi.</summary>
public sealed class SubscriptionTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();

    private static Subscription New() => Subscription.Start(UserId, "cop_premium", new byte[32], new byte[48], 1, Start);

    private static DateTimeOffset MinusWeek(DateTimeOffset e) => PlanPeriods.Add(e, PlanPeriod.Week, -1);

    private static SubscriptionOptions Options()
    {
        var o = new SubscriptionOptions { PackageName = "ai.copcatan.app", ProductId = "cop_premium" };
        o.Plans["weekly"] = new PlanOptions { AnalysisLimit = 40, Period = PlanPeriod.Week };
        o.Plans["monthly"] = new PlanOptions { AnalysisLimit = 150, Period = PlanPeriod.Month };
        o.Plans["yearly"] = new PlanOptions { AnalysisLimit = 1100, Period = PlanPeriod.Year };
        o.Trial.AnalysisLimit = 15;
        o.Trial.Days = 7;
        return o;
    }

    [Fact]
    public void Deneme_havuzu_ayri_ucretli_donem_deneme_bitisinden_baslar()
    {
        var s = New();
        s.Apply(SubscriptionState.InTrial, "weekly", true, Start.AddDays(7), true, MinusWeek, Start);
        var trialPool = s.QuotaPoolId();
        Assert.Equal(Start, s.QuotaPeriodStart);
        Assert.EndsWith(":t", trialPool, StringComparison.Ordinal);

        s.Apply(SubscriptionState.Active, "weekly", false, Start.AddDays(14), true, MinusWeek, Start.AddDays(7));

        Assert.Equal(Start.AddDays(7), s.QuotaPeriodStart);
        Assert.NotEqual(trialPool, s.QuotaPoolId());
        Assert.EndsWith(":p", s.QuotaPoolId(), StringComparison.Ordinal);
    }

    [Fact]
    public void Yenileme_yeni_havuz_acar_grace_ve_on_hold_acmaz()
    {
        var s = New();
        s.Apply(SubscriptionState.Active, "weekly", false, Start.AddDays(7), true, MinusWeek, Start);
        var first = s.QuotaPoolId();

        // Ödeme alınamadı: grace bitişi uzar ama havuz aynı kalır (ücretsiz yeni havuz yok).
        s.Apply(SubscriptionState.InGracePeriod, "weekly", false, Start.AddDays(10), true, MinusWeek, Start.AddDays(7));
        Assert.Equal(first, s.QuotaPoolId());
        s.Apply(SubscriptionState.OnHold, "weekly", false, Start.AddDays(10), true, MinusWeek, Start.AddDays(10));
        Assert.Equal(first, s.QuotaPoolId());
        Assert.False(s.GrantsEntitlement(Start.AddDays(9)));

        // Ödeme toparlandı: yeni dönem.
        s.Apply(SubscriptionState.Active, "weekly", false, Start.AddDays(18), true, MinusWeek, Start.AddDays(11));
        Assert.Equal(Start.AddDays(11), s.QuotaPeriodStart);
        Assert.NotEqual(first, s.QuotaPoolId());
    }

    [Fact]
    public void Iptal_sure_sonuna_kadar_yetki_verir_havuz_degismez()
    {
        var s = New();
        s.Apply(SubscriptionState.Active, "monthly", false, Start.AddMonths(1), true, e => e.AddMonths(-1), Start);
        var pool = s.QuotaPoolId();

        s.Apply(SubscriptionState.Canceled, "monthly", false, Start.AddMonths(1), false, e => e.AddMonths(-1), Start.AddDays(3));

        Assert.True(s.GrantsEntitlement(Start.AddDays(20)));
        Assert.False(s.GrantsEntitlement(Start.AddMonths(1)));
        Assert.Equal(pool, s.QuotaPoolId());
    }

    [Fact]
    public void Iade_yetkiyi_hemen_bitirir_eski_plan_devredilir()
    {
        var refunded = New();
        refunded.Apply(SubscriptionState.Active, "yearly", false, Start.AddYears(1), true, e => e.AddYears(-1), Start);
        refunded.Revoke(Start.AddDays(2));
        Assert.Equal(SubscriptionState.Revoked, refunded.State);
        Assert.False(refunded.GrantsEntitlement(Start.AddDays(2)));

        var old = New();
        old.Apply(SubscriptionState.Active, "weekly", false, Start.AddDays(7), true, MinusWeek, Start);
        old.Supersede(Start.AddDays(1));
        Assert.Equal(SubscriptionState.Expired, old.State);
        Assert.False(old.GrantsEntitlement(Start.AddDays(1)));
    }

    [Fact]
    public void Yetki_plan_limitini_yapilandirmadan_alir()
    {
        var o = Options();
        var trial = New();
        trial.Apply(SubscriptionState.InTrial, "yearly", true, Start.AddDays(7), true, e => e.AddYears(-1), Start);
        var paid = New();
        paid.Apply(SubscriptionState.Active, "weekly", false, Start.AddDays(7), true, MinusWeek, Start);

        var t = SubscriptionEntitlementService.For(trial, o);
        var p = SubscriptionEntitlementService.For(paid, o);
        o.Plans["weekly"].AnalysisLimit = 25;
        var changed = SubscriptionEntitlementService.For(paid, o);
        o.Plans.Remove("weekly");
        var removed = SubscriptionEntitlementService.For(paid, o);

        Assert.True(t.IsTrial);
        Assert.Equal(15, t.PoolAnalysisLimit);
        Assert.Equal(40, p.PoolAnalysisLimit);
        Assert.Equal(Start.AddDays(7), p.PoolEndsAt);
        Assert.Equal(25, changed.PoolAnalysisLimit);
        Assert.Equal(0, removed.PoolAnalysisLimit);
    }

    [Fact]
    public void Ayarlar_kotasiz_gecersiz_varsayilanlarla_gecerli()
    {
        Assert.False(new SubscriptionOptions().IsValid());
        Assert.True(Options().IsValid());

        var zero = Options();
        zero.Plans["weekly"].AnalysisLimit = 0;
        Assert.False(zero.IsValid());

        var trial = Options();
        trial.Trial.Days = 0;
        Assert.False(trial.IsValid());
    }

    [Theory]
    [InlineData(PlaySubscriptionState.Active, false, SubscriptionState.Active)]
    [InlineData(PlaySubscriptionState.Active, true, SubscriptionState.InTrial)]
    [InlineData(PlaySubscriptionState.InGracePeriod, false, SubscriptionState.InGracePeriod)]
    [InlineData(PlaySubscriptionState.OnHold, false, SubscriptionState.OnHold)]
    [InlineData(PlaySubscriptionState.Paused, false, SubscriptionState.OnHold)]
    [InlineData(PlaySubscriptionState.Canceled, true, SubscriptionState.Canceled)]
    [InlineData(PlaySubscriptionState.Expired, false, SubscriptionState.Expired)]
    [InlineData(PlaySubscriptionState.PendingPurchaseCanceled, false, SubscriptionState.Expired)]
    public void Play_durumu_eslenir(PlaySubscriptionState play, bool freeTrial, SubscriptionState expected)
    {
        var purchase = new PlaySubscription(play, "cop_premium", "weekly", Start, Start.AddDays(7), true, freeTrial, false, null, null, false);

        Assert.Equal(expected, SubscriptionService.MapState(purchase));
    }

    [Theory]
    [InlineData("SUBSCRIPTION_STATE_ACTIVE", PlaySubscriptionState.Active)]
    [InlineData("SUBSCRIPTION_STATE_IN_GRACE_PERIOD", PlaySubscriptionState.InGracePeriod)]
    [InlineData("SUBSCRIPTION_STATE_ON_HOLD", PlaySubscriptionState.OnHold)]
    [InlineData("SUBSCRIPTION_STATE_CANCELED", PlaySubscriptionState.Canceled)]
    [InlineData("SUBSCRIPTION_STATE_EXPIRED", PlaySubscriptionState.Expired)]
    [InlineData("SUBSCRIPTION_STATE_PENDING", PlaySubscriptionState.Pending)]
    [InlineData("bilinmeyen", PlaySubscriptionState.Unspecified)]
    public void Google_durum_metni_eslenir(string value, PlaySubscriptionState expected) =>
        Assert.Equal(expected, GooglePlayDeveloperApi.MapState(value));

    [Fact]
    public void Kalan_analiz_ton_duzeltme_birimini_yukari_yuvarlar()
    {
        var usage = new UsageQuotaOptions { RefinesPerAnalysis = 4 };

        Assert.Equal(15, usage.RemainingAnalyses(15, 0));
        Assert.Equal(14, usage.RemainingAnalyses(15, 1));
        Assert.Equal(14, usage.RemainingAnalyses(15, 4));
        Assert.Equal(0, usage.RemainingAnalyses(15, 100));
    }

    [Fact]
    public void Hesap_kimligi_deterministik_ve_kullaniciya_ozgu()
    {
        var id = PurchaseTokens.AccountId(UserId);

        Assert.Equal(64, id.Length);
        Assert.Equal(id, PurchaseTokens.AccountId(UserId));
        Assert.NotEqual(id, PurchaseTokens.AccountId(Guid.NewGuid()));
        Assert.DoesNotContain(UserId.ToString("N"), id, StringComparison.Ordinal);
        Assert.False(PurchaseTokens.IsWellFormed("a b"));
        Assert.False(PurchaseTokens.IsWellFormed(new string('a', PurchaseTokens.MaxLength + 1)));
    }
}
