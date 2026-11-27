using System.Net;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.Consent.Domain;
using Copcatan.Consent.Infrastructure.Persistence;
using Copcatan.Identity.Infrastructure.Deletion;
using Copcatan.Identity.Infrastructure.Persistence;
using Copcatan.Platform.Infrastructure.Persistence;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Copcatan.IntegrationTests;

/// <summary>Kalıcı hesap silme (§8, ADR-047): kişisel veri gider, kötüye kullanım ve mali kayıtlar kimliksiz kalır.</summary>
public sealed class AccountPurgeTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Talep_edilen_hesap_kalici_silinir_hak_defteri_ve_hos_geldin_kaydi_kalir()
    {
        var client = new AuthClient(fixture.Factory.CreateClient());
        var tokens = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct, email: "silinecek@example.com");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var consent = scope.ServiceProvider.GetRequiredService<ConsentDbContext>();
            consent.ConsentRecords.Add(ConsentRecord.Grant(tokens.UserId, ConsentType.ScreenCapture, "2026-11", DateTimeOffset.UtcNow));
            await consent.SaveChangesAsync(Ct);
        }

        using var delete = await client.SendAuthorizedAsync(HttpMethod.Delete, "/v1/me", tokens.AccessToken, Ct);
        Assert.Equal(HttpStatusCode.Accepted, delete.StatusCode);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            // Varsayılan bekleme dolmadan toplu tur bu hesabı silmez.
            var waiting = ActivatorUtilities.CreateInstance<AccountPurgeService>(
                scope.ServiceProvider, Options.Create(new AccountPurgeOptions { PurgeAfter = TimeSpan.FromDays(29) }));
            await waiting.PurgeDueAsync(Ct);
            Assert.True(await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Users.AnyAsync(u => u.Id == tokens.UserId, Ct));

            Assert.True(await scope.ServiceProvider.GetRequiredService<AccountPurgeService>().PurgeUserAsync(tokens.UserId, Ct));
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var identity = sp.GetRequiredService<IdentityDbContext>();
            Assert.False(await identity.Users.AnyAsync(u => u.Id == tokens.UserId, Ct));
            Assert.False(await identity.Devices.AnyAsync(d => d.UserId == tokens.UserId, Ct));
            Assert.False(await identity.RefreshTokens.AnyAsync(t => t.UserId == tokens.UserId, Ct));

            var consent = await sp.GetRequiredService<ConsentDbContext>().ConsentRecords.AsNoTracking().SingleAsync(r => r.UserId == tokens.UserId, Ct);
            Assert.NotNull(consent.WithdrawnAt);

            var credits = sp.GetRequiredService<SubscriptionsDbContext>();
            Assert.True(await credits.CreditLedger.AnyAsync(e => e.UserId == tokens.UserId && e.Kind == CreditEntryKind.Welcome, Ct));
            Assert.True(await credits.WelcomeGrants.AnyAsync(g => g.UserId == tokens.UserId, Ct));

            var audit = await sp.GetRequiredService<PlatformDbContext>().AuditLogs.AsNoTracking()
                .Where(a => a.UserId == tokens.UserId && a.EventType == AuditEventTypes.AccountPurged).CountAsync(Ct);
            Assert.Equal(1, audit);

            // Silme talebi olmayan hesap tek tek bile silinemez.
            var other = await client.SignInAsync(AuthClient.NewSubject(), AuthClient.NewDeviceId(), Ct);
            Assert.False(await sp.GetRequiredService<AccountPurgeService>().PurgeUserAsync(other.UserId, Ct));
        }
    }
}
