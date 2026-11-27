using Copcatan.Identity.Infrastructure.Auth;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests;

/// <summary>F6.1 mesaj hakkı (ADR-038): defter işaretleri, kara liste borcu, maliyet ve kademe ayarları.</summary>
public sealed class CreditTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.NewGuid();

    private static CreditOptions Options()
    {
        var o = new CreditOptions { PackageName = "ai.copcatan.app", WelcomeCredits = 10, FreeRefinesPerAnalysis = 3 };
        o.Packages["credits_50"] = 50;
        o.Packages["credits_1000"] = 1000;
        o.Costs.Analyze = 1;
        o.Costs.Refine = 1;
        o.ProfileTiers.Add(new ProfileTier { MaxScreens = 5, Cost = 1 });
        o.ProfileTiers.Add(new ProfileTier { MaxScreens = 20, Cost = 2 });
        o.ProfileTiers.Add(new ProfileTier { MaxScreens = 50, Cost = 3 });
        o.RefundWindow.Hours = 48;
        o.RefundWindow.DailyLimit = 50;
        return o;
    }

    [Theory]
    [InlineData(CreditEntryKind.Welcome, 10)]
    [InlineData(CreditEntryKind.Purchase, 50)]
    [InlineData(CreditEntryKind.ConsumeReversal, 1)]
    [InlineData(CreditEntryKind.Consume, -1)]
    [InlineData(CreditEntryKind.Void, -50)]
    [InlineData(CreditEntryKind.DeviceDebt, -100)]
    public void Defter_hareketi_turune_uygun_isaret_ister(CreditEntryKind kind, int delta)
    {
        var entry = CreditLedgerEntry.Create(UserId, kind, delta, "ref", Now);

        Assert.Equal(delta, entry.Delta);
        Assert.Throws<ArgumentException>(() => CreditLedgerEntry.Create(UserId, kind, -delta, "ref", Now));
        Assert.Throws<ArgumentException>(() => CreditLedgerEntry.Create(UserId, kind, 0, "ref", Now));
    }

    [Fact]
    public void Kara_liste_borcu_birikir_kuculmez()
    {
        var block = CreditBlock.Create(new byte[32], CreditBlockKind.Device, 50, Now);

        block.Raise(30, Now.AddDays(1));
        Assert.Equal(50, block.Debt);
        block.Raise(150, Now.AddDays(2));
        Assert.Equal(150, block.Debt);
        Assert.Equal(Now.AddDays(2), block.UpdatedAt);
    }

    [Fact]
    public void Satin_alim_bir_kez_voided_olur()
    {
        var purchase = CreditPurchase.Credit(UserId, "credits_50", new byte[32], new byte[48], 1, 50, Now);

        purchase.MarkConsumed(Now);
        Assert.Equal(CreditPurchaseState.Consumed, purchase.State);
        Assert.True(purchase.MarkVoided(Now));
        Assert.False(purchase.MarkVoided(Now));
        purchase.MarkConsumed(Now);
        Assert.Equal(CreditPurchaseState.Voided, purchase.State);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(20, 2)]
    [InlineData(21, 3)]
    [InlineData(50, 3)]
    [InlineData(51, null)]
    [InlineData(0, null)]
    public void Profil_hakki_ekran_kademesine_gore(int screens, int? expected) =>
        Assert.Equal(expected, Options().ProfileCost(screens));

    [Fact]
    public void Ilk_3_ton_duzeltme_ucretsiz_ayardan()
    {
        var o = Options();
        var pricing = new CreditPricing(new StaticOptions(o));

        Assert.Equal([0, 0, 0, 1, 1], Enumerable.Range(0, 5).Select(pricing.RefineCost));
        o.FreeRefinesPerAnalysis = 0;
        Assert.Equal(1, pricing.RefineCost(0));
        Assert.Equal(1, pricing.AnalyzeCost);
    }

    [Fact]
    public void Ayarlar_paketsiz_veya_kademesiz_gecersiz()
    {
        Assert.True(Options().IsValid());
        Assert.False(new CreditOptions().IsValid());

        var noWindow = Options();
        noWindow.RefundWindow.DailyLimit = 0;
        Assert.False(noWindow.IsValid());

        var zeroPackage = Options();
        zeroPackage.Packages["credits_50"] = 0;
        Assert.False(zeroPackage.IsValid());
    }

    [Theory]
    [InlineData("9774d56d682e549c", "9774d56d682e549c")]
    [InlineData(null, "install-id")]
    [InlineData("", "install-id")]
    [InlineData("a b", "install-id")]
    public void Cihaz_sinyali_gecersizse_kurulum_kimligi(string? signal, string expected) =>
        Assert.Equal(expected, AuthService.SignalOrFallback(signal, "install-id"));

    private sealed class StaticOptions(CreditOptions value) : IOptionsMonitor<CreditOptions>
    {
        public CreditOptions CurrentValue => value;

        public CreditOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<CreditOptions, string?> listener) => null;
    }
}
