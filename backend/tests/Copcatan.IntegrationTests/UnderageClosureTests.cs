using System.Net;
using Copcatan.Identity.Infrastructure.Admin;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>§4.6 "beyanı yanlış çıkan hesap kapatılır" (ADR-054).</summary>
public sealed class UnderageClosureTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Kapatilan_hesap_ayni_Google_hesabi_veya_cihazla_geri_donemez()
    {
        var client = new AuthClient(fixture.Factory.CreateClient());
        var subject = AuthClient.NewSubject();
        var device = AuthClient.NewDeviceId();
        var tokens = await client.SignInAsync(subject, device, Ct);

        Assert.True(await UnderageAccountClosure.CloseAsync(fixture.Factory.Services, tokens.UserId, Ct));

        using var refresh = await client.RefreshAsync(tokens.RefreshToken, device, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        foreach (var (s, d) in new[] { (subject, AuthClient.NewDeviceId()), (AuthClient.NewSubject(), device) })
        {
            var nonce = await client.GetNonceAsync(Ct);
            using var again = await client.SignInRawAsync(TestGoogle.IdToken(s, nonce), d, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
            Assert.Equal("age_restricted", await AuthClient.ProblemCodeAsync(again, Ct));
        }

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        Assert.NotNull((await db.Users.SingleAsync(u => u.Id == tokens.UserId, Ct)).DeletionRequestedAt);
    }

    [Fact]
    public async Task Bilinmeyen_kullanici_ve_hatali_arguman()
    {
        Assert.False(await UnderageAccountClosure.CloseAsync(fixture.Factory.Services, Guid.NewGuid(), Ct));
        using var output = new StringWriter();
        Assert.Equal(2, await UnderageAccountClosure.RunAsync(fixture.Factory.Services, [UnderageAccountClosure.Verb, "x"], output, Ct));
    }
}
