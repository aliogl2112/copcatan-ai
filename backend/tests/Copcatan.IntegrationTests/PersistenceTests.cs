using System.Security.Cryptography;
using Copcatan.Consent.Domain;
using Copcatan.Consent.Infrastructure.Persistence;
using Copcatan.Identity.Domain;
using Copcatan.Identity.Infrastructure.Persistence;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Persistence;
using Copcatan.Usage.Domain;
using Copcatan.Usage.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>Gerçek SQL Server'da eşleme, benzersizlik, datetimeoffset ve rowversion davranışı.</summary>
public sealed class PersistenceTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] RandomBytes(int length) => RandomNumberGenerator.GetBytes(length);

    private T Context<T>(out IServiceScope scope)
        where T : DbContext
    {
        scope = fixture.Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    [Fact]
    public async Task Identity_kullanici_cihaz_ve_token_kaydedilir()
    {
        var subject = $"sub-{Guid.NewGuid():N}";
        Guid userId;
        var db = Context<IdentityDbContext>(out var scope);
        using (scope)
        {
            var user = User.Register(subject, Now);
            user.SetEncryptedEmail(RandomBytes(60), RandomBytes(32), 1);
            user.ConfirmAdult(Now);
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            userId = user.Id;

            var device = Device.Register(userId, RandomBytes(40), RandomBytes(32), 1, Now);
            db.Devices.Add(device);
            await db.SaveChangesAsync(Ct);
            db.RefreshTokens.Add(RefreshToken.Issue(userId, device.Id, Guid.NewGuid(), RandomBytes(32), Now, TimeSpan.FromDays(30)));
            await db.SaveChangesAsync(Ct);
        }

        using var readScope = fixture.Factory.Services.CreateScope();
        var read = readScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var stored = await read.Users.SingleAsync(u => u.GoogleSubject == subject, Ct);
        Assert.Equal(userId, stored.Id);
        Assert.Equal(Now, stored.AdultConfirmedAt);
        Assert.Equal(TimeSpan.Zero, stored.CreatedAt.Offset);
        Assert.NotEmpty(stored.RowVersion);
        Assert.Equal(32, stored.EmailBlindIndex!.Length);
        Assert.Equal(1, await read.RefreshTokens.CountAsync(t => t.UserId == userId, Ct));
    }

    [Fact]
    public async Task Ayni_google_sub_ikinci_kez_eklenemez()
    {
        var subject = $"sub-{Guid.NewGuid():N}";
        var db = Context<IdentityDbContext>(out var scope);
        using (scope)
        {
            db.Users.Add(User.Register(subject, Now));
            await db.SaveChangesAsync(Ct);
            db.Users.Add(User.Register(subject, Now));

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    public async Task Abonelik_durumu_ve_ayni_rtdn_mesaji_tekrar_islenmez()
    {
        var userId = Guid.NewGuid();
        var tokenHash = RandomBytes(32);
        var messageId = $"msg-{Guid.NewGuid():N}";
        var db = Context<SubscriptionsDbContext>(out var scope);
        using (scope)
        {
            var subscription = Subscription.Start(userId, "cop_premium", tokenHash, RandomBytes(40), 1, Now);
            subscription.Apply(SubscriptionState.InTrial, "yearly", true, Now.AddDays(7), true, e => e.AddYears(-1), Now);
            db.Subscriptions.Add(subscription);
            db.PurchaseEvents.Add(PurchaseEvent.Receive(messageId, tokenHash, 4, Now, Now));
            await db.SaveChangesAsync(Ct);

            db.PurchaseEvents.Add(PurchaseEvent.Receive(messageId, tokenHash, 4, Now, Now));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }

        using var readScope = fixture.Factory.Services.CreateScope();
        var read = readScope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
        var stored = await read.Subscriptions.SingleAsync(s => s.UserId == userId, Ct);
        Assert.Equal(SubscriptionState.InTrial, stored.State);
        Assert.True(stored.GrantsEntitlement(Now.AddDays(1)));
    }

    [Fact]
    public async Task Kullanim_sayaci_eszamanli_guncellemede_rowversion_catismasi_verir()
    {
        var userId = Guid.NewGuid();
        var db = Context<UsageDbContext>(out var scope);
        using (scope)
        {
            db.UsageCounters.Add(UsageCounter.Start(userId, Now));
            await db.SaveChangesAsync(Ct);
        }

        var first = Context<UsageDbContext>(out var firstScope);
        var second = Context<UsageDbContext>(out var secondScope);
        using (firstScope)
        using (secondScope)
        {
            var a = await first.UsageCounters.SingleAsync(c => c.UserId == userId, Ct);
            var b = await second.UsageCounters.SingleAsync(c => c.UserId == userId, Ct);
            a.TryIncrement(150, Now);
            b.TryIncrement(150, Now);
            await first.SaveChangesAsync(Ct);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    public async Task Riza_ve_geri_bildirim_kaydedilir()
    {
        var userId = Guid.NewGuid();
        var consentDb = Context<ConsentDbContext>(out var consentScope);
        var suggestionsDb = Context<SuggestionsDbContext>(out var suggestionsScope);
        using (consentScope)
        using (suggestionsScope)
        {
            var consent = ConsentRecord.Grant(userId, ConsentType.CrossBorderTransfer, "2026-11", Now);
            consent.Withdraw(Now.AddHours(1));
            consentDb.ConsentRecords.Add(consent);
            suggestionsDb.Feedback.Add(Feedback.Submit(userId, SuggestionStyle.Flirty, true, Now));
            await consentDb.SaveChangesAsync(Ct);
            await suggestionsDb.SaveChangesAsync(Ct);
        }

        using var readScope = fixture.Factory.Services.CreateScope();
        var storedConsent = await readScope.ServiceProvider.GetRequiredService<ConsentDbContext>().ConsentRecords.SingleAsync(c => c.UserId == userId, Ct);
        var storedFeedback = await readScope.ServiceProvider.GetRequiredService<SuggestionsDbContext>().Feedback.SingleAsync(f => f.UserId == userId, Ct);
        Assert.Equal(ConsentType.CrossBorderTransfer, storedConsent.Type);
        Assert.False(storedConsent.IsActive);
        Assert.Equal(SuggestionStyle.Flirty, storedFeedback.Style);
    }
}
