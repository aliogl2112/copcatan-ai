using Copcatan.Consent.Domain;
using Copcatan.Identity.Domain;
using Copcatan.Subscriptions.Domain;
using Copcatan.Suggestions.Domain;
using Copcatan.Usage.Domain;

namespace Copcatan.UnitTests;

public sealed class DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();

    private static byte[] Bytes(int length) => Enumerable.Repeat((byte)7, length).ToArray();

    private static Subscription Sub(SubscriptionState state, string plan, DateTimeOffset expires, bool autoRenewing = true, bool trial = false)
    {
        var subscription = Subscription.Start(UserId, "cop_premium", Bytes(32), Bytes(40), 1, Now);
        subscription.Apply(state, plan, trial, expires, autoRenewing, e => e.AddMonths(-1), Now);
        return subscription;
    }

    [Fact]
    public void Yetiskin_onayi_ilk_zamani_korur()
    {
        var user = User.Register("google-sub-1", Now);

        user.ConfirmAdult(Now);
        user.ConfirmAdult(Now.AddDays(1));

        Assert.Equal(Now, user.AdultConfirmedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Bos_google_sub_reddedilir(string sub) =>
        Assert.ThrowsAny<ArgumentException>(() => User.Register(sub, Now));

    [Fact]
    public void Blind_index_32_bayt_olmali()
    {
        var user = User.Register("google-sub-1", Now);

        Assert.Throws<ArgumentException>(() => user.SetEncryptedEmail(Bytes(64), Bytes(16), 1));
    }

    [Fact]
    public void Refresh_token_bir_kez_tuketilir_ikinci_kullanim_reddedilir()
    {
        var token = RefreshToken.Issue(UserId, Guid.NewGuid(), Guid.NewGuid(), Bytes(32), Now, TimeSpan.FromDays(30));

        Assert.True(token.TryConsume(Now.AddMinutes(1)));
        Assert.False(token.TryConsume(Now.AddMinutes(2)));
        Assert.False(token.IsActive(Now.AddMinutes(2)));
    }

    [Fact]
    public void Suresi_dolan_refresh_token_aktif_degil()
    {
        var token = RefreshToken.Issue(UserId, Guid.NewGuid(), Guid.NewGuid(), Bytes(32), Now, TimeSpan.FromDays(30));

        Assert.False(token.IsActive(Now.AddDays(30)));
    }

    [Theory]
    [InlineData(SubscriptionState.InTrial, true)]
    [InlineData(SubscriptionState.Active, true)]
    [InlineData(SubscriptionState.InGracePeriod, true)]
    [InlineData(SubscriptionState.Canceled, true)]
    [InlineData(SubscriptionState.OnHold, false)]
    [InlineData(SubscriptionState.Expired, false)]
    [InlineData(SubscriptionState.Revoked, false)]
    public void Abonelik_yetkisi_duruma_gore(SubscriptionState state, bool expected)
    {
        var subscription = Sub(state, "monthly", Now.AddDays(30));

        Assert.Equal(expected, subscription.GrantsEntitlement(Now.AddDays(1)));
    }

    [Fact]
    public void Iptal_edilen_abonelik_sure_bitince_yetki_vermez()
    {
        var subscription = Sub(SubscriptionState.Canceled, "weekly", Now.AddDays(7), autoRenewing: false);

        Assert.False(subscription.GrantsEntitlement(Now.AddDays(7)));
    }

    [Fact]
    public void Gunluk_sayac_limitte_durur()
    {
        var counter = UsageCounter.Start(UserId, Now);

        Assert.True(counter.TryIncrement(2, Now));
        Assert.True(counter.TryIncrement(2, Now));
        Assert.False(counter.TryIncrement(2, Now));
        Assert.Equal(2, counter.AnalysisCount);
        Assert.Equal(new DateOnly(2026, 11, 26), counter.Day);
    }

    [Fact]
    public void Sayac_gunu_utc_ile_hesaplanir()
    {
        var istanbulGeceYarisi = new DateTimeOffset(2026, 11, 27, 1, 0, 0, TimeSpan.FromHours(3));

        Assert.Equal(new DateOnly(2026, 11, 26), UsageCounter.Start(UserId, istanbulGeceYarisi).Day);
    }

    [Fact]
    public void Riza_geri_cekilince_kayit_kalir_pasif_olur()
    {
        var consent = ConsentRecord.Grant(UserId, ConsentType.AiProcessing, "2026-11", Now);

        consent.Withdraw(Now.AddDays(1));

        Assert.False(consent.IsActive);
        Assert.Equal(Now, consent.GrantedAt);
    }

    [Fact]
    public void Tanimsiz_ton_reddedilir() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Feedback.Submit(UserId, (SuggestionStyle)99, true, Now));
}
