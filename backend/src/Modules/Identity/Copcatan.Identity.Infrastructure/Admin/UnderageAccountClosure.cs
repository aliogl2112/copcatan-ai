using System.Globalization;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Domain;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Identity.Infrastructure.Admin;

/// <summary>
/// §4.6 "beyanı yanlış çıkan hesap kapatılır" (ADR-054). Yalnızca sunucu yöneticisinde:
/// <c>dotnet Copcatan.Api.dll account-close-underage &lt;userId&gt;</c>. Google hesabı ve kullanıcının tüm cihazları yaş
/// kilidine alınır (yeni hesapla dönüş engellenir), oturumlar kapanır, kalıcı silme işi (ADR-047) başlar.
/// Denetim kaydı PII'sizdir; açık kimlik yazılmaz.
/// </summary>
public static class UnderageAccountClosure
{
    public const string Verb = "account-close-underage";

    public static async Task<bool> CloseAsync(IServiceProvider services, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<IdentityDbContext>();
            var encryptor = sp.GetRequiredService<IFieldEncryptor>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct).ConfigureAwait(false);
            if (user is null)
            {
                return false;
            }

            var locks = new List<(AgeGateLockKind Kind, byte[] Index)>
            {
                (AgeGateLockKind.GoogleAccount, encryptor.BlindIndex(user.GoogleSubject, IdentityCryptoPurposes.GoogleSubject)),
            };
            var devices = await db.Devices.Where(d => d.UserId == userId)
                .Select(d => d.IdentifierBlindIndex).ToListAsync(ct).ConfigureAwait(false);
            locks.AddRange(devices.Select(index => (AgeGateLockKind.Device, index)));
            foreach (var (kind, index) in locks)
            {
                if (!await db.AgeGateLocks.AnyAsync(l => l.Kind == kind && l.BlindIndex == index, ct).ConfigureAwait(false))
                {
                    db.AgeGateLocks.Add(AgeGateLock.Create(kind, index, now));
                }
            }

            user.RequestDeletion(now);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTimeOffset?)now), ct).ConfigureAwait(false);
            await sp.GetRequiredService<IAuditLog>()
                .WriteAsync(new AuditEvent(AuditEventTypes.AccountClosedUnderage, AuditOutcome.Success, userId), ct).ConfigureAwait(false);
            return true;
        }
    }

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        var position = args.ToList().FindIndex(a => string.Equals(a, Verb, StringComparison.OrdinalIgnoreCase));
        if (position < 0 || position + 1 >= args.Count || !Guid.TryParse(args[position + 1], CultureInfo.InvariantCulture, out var userId))
        {
            await output.WriteLineAsync($"Kullanım: {Verb} <userId>").ConfigureAwait(false);
            return 2;
        }

        var closed = await CloseAsync(services, userId, ct).ConfigureAwait(false);
        await output.WriteLineAsync(closed ? "Hesap kapatıldı, yaş kilidi yazıldı, kalıcı silme sıraya alındı." : "Kullanıcı bulunamadı.").ConfigureAwait(false);
        return closed ? 0 : 1;
    }
}
