using Copcatan.Identity.Domain;
using Copcatan.Platform.Domain;

namespace Copcatan.UnitTests;

public sealed class F2DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Tercih_guncellemesi_kismi_ve_gecersiz_degerde_hicbir_alan_yazilmaz()
    {
        var user = User.Register("g-1", Now);

        user.UpdatePreferences("tr", null, null, Now);
        Assert.Equal("tr", user.PreferredLanguage);
        Assert.Null(user.ThemePreference);
        Assert.Equal(Now, user.PreferencesUpdatedAt);

        Assert.Throws<ArgumentException>(() => user.UpdatePreferences("en", "neon", true, Now.AddMinutes(1)));
        Assert.Equal("tr", user.PreferredLanguage);
        Assert.False(user.DetectMessageLanguage);
        Assert.Equal(Now, user.PreferencesUpdatedAt);

        user.UpdatePreferences("tr", null, null, Now.AddMinutes(2));
        Assert.Equal(Now, user.PreferencesUpdatedAt);
    }

    [Fact]
    public void Tur_tamamlanma_zamani_ilk_degerinde_kalir()
    {
        var user = User.Register("g-2", Now);
        Assert.Null(user.TourCompletedAt);

        user.CompleteTour(Now);
        user.CompleteTour(Now.AddDays(1));
        Assert.Equal(Now, user.TourCompletedAt);
    }

    [Fact]
    public void Kosul_surumu_degisince_kabul_zamani_guncellenir()
    {
        var user = User.Register("sub", Now);

        user.AcceptTerms("2026-11", Now);
        user.AcceptTerms("2026-11", Now.AddDays(1));
        Assert.Equal(Now, user.TermsAcceptedAt);

        user.AcceptTerms("2027-01", Now.AddDays(2));
        Assert.Equal("2027-01", user.TermsVersion);
        Assert.Equal(Now.AddDays(2), user.TermsAcceptedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1990-01-01 doğum")]
    [InlineData("<script>")]
    [InlineData("123456789012345678901234567890123")]
    public void Gecersiz_kosul_surumu_reddedilir(string version) =>
        Assert.Throws<ArgumentException>(() => User.Register("sub", Now).AcceptTerms(version, Now));

    [Fact]
    public void Yas_kilidi_32_bayt_blind_index_ister()
    {
        Assert.Equal(AgeGateLockKind.GoogleAccount, AgeGateLock.Create(AgeGateLockKind.GoogleAccount, new byte[32], Now).Kind);
        Assert.Throws<ArgumentException>(() => AgeGateLock.Create(AgeGateLockKind.Device, new byte[16], Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => AgeGateLock.Create((AgeGateLockKind)9, new byte[32], Now));
    }

    [Fact]
    public void Kaldirilan_cihaz_yeniden_etkinlesir()
    {
        var device = Device.Register(Guid.NewGuid(), [1], new byte[32], 1, Now);
        device.Revoke(Now.AddHours(1));

        device.Reactivate(Now.AddHours(2));

        Assert.Null(device.RevokedAt);
        Assert.Equal(Now.AddHours(2), device.LastSeenAt);
    }

    [Theory]
    [InlineData("auth.login.failed", "invalid_nonce")]
    [InlineData("identity.device.revoked", null)]
    public void Denetim_kaydi_sabit_kodlarla_olusur(string eventType, string? reason)
    {
        var entry = AuditLogEntry.Create(eventType, 1, Guid.NewGuid(), null, reason, "0123456789abcdef0123456789abcdef", Now);

        Assert.Equal(eventType, entry.EventType);
        Assert.Equal(reason, entry.Reason);
    }

    [Theory]
    [InlineData("auth.login.failed", "kisi@example.com")]
    [InlineData("auth.login.failed", "serbest metin")]
    [InlineData("Auth.Login", null)]
    public void Denetim_kaydina_serbest_metin_ve_pii_yazilamaz(string eventType, string? reason) =>
        Assert.Throws<ArgumentException>(() => AuditLogEntry.Create(eventType, 2, null, null, reason, null, Now));

    [Fact]
    public void AppConfig_anahtar_ve_deger_sinirlari()
    {
        var entry = AppConfigEntry.Create("suggestions.kill_switch", "off", Now);
        entry.Update("on", Now.AddMinutes(1));

        Assert.Equal("on", entry.Value);
        Assert.Throws<ArgumentException>(() => AppConfigEntry.Create("bosluklu anahtar", "x", Now));
        Assert.Throws<ArgumentException>(() => entry.Update(new string('x', AppConfigEntry.ValueMaxLength + 1), Now));
    }
}
