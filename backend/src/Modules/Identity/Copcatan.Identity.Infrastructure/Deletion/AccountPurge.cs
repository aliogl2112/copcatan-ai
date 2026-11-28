using Copcatan.BuildingBlocks.Accounts;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Identity.Infrastructure.Deletion;

/// <summary>Kalıcı hesap silme ayarları (§8, ADR-047).</summary>
public sealed class AccountPurgeOptions
{
    public const string SectionName = "Identity:Deletion";

    /// <summary>Talepten sonra kalıcı silmeye kadar bekleme; §8 üst sınırı 30 gündür.</summary>
    public TimeSpan PurgeAfter { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(1);

    public int BatchSize { get; set; } = 20;

    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Silme talebinin üzerinden <see cref="AccountPurgeOptions.PurgeAfter"/> geçmiş hesapları kalıcı siler: önce tüm
/// modüllerin <see cref="IAccountDataEraser"/>'ları, sonra Identity'nin kendi verisi (refresh token, cihaz, kullanıcı;
/// şifreli e-posta kullanıcı satırıyla gider). Yaş kilidi ve hak kötüye kullanım kayıtları blind index'lidir, kullanıcıya
/// bağlı değildir ve kalır. Bir hesapta hata olursa diğerleri sürer; o hesap sonraki turda yeniden denenir.
/// </summary>
public sealed partial class AccountPurgeService(
    IdentityDbContext db,
    IEnumerable<IAccountDataEraser> erasers,
    IAuditLog audit,
    IOptions<AccountPurgeOptions> options,
    TimeProvider time,
    ILogger<AccountPurgeService> logger)
{
    /// <returns>Kalıcı silinen hesap sayısı.</returns>
    public async Task<int> PurgeDueAsync(CancellationToken ct)
    {
        var o = options.Value;
        var cutoff = time.GetUtcNow() - o.PurgeAfter;
        var due = await db.Users.AsNoTracking()
            .Where(u => u.DeletionRequestedAt != null && u.DeletionRequestedAt <= cutoff)
            .OrderBy(u => u.DeletionRequestedAt)
            .Select(u => u.Id)
            .Take(o.BatchSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var purged = 0;
        foreach (var userId in due)
        {
            try
            {
                await PurgeUserAsync(userId, ct).ConfigureAwait(false);
                purged++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }

        return purged;
    }

    /// <summary>Tek hesabı kalıcı siler; yalnızca silme talebi olan hesap için çalışır (yanlışlıkla silmeye karşı).</summary>
    public async Task<bool> PurgeUserAsync(Guid userId, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.DeletionRequestedAt != null, ct).ConfigureAwait(false))
        {
            return false;
        }

        foreach (var eraser in erasers)
        {
            await eraser.EraseAsync(userId, ct).ConfigureAwait(false);
        }

        await db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        await db.Devices.Where(d => d.UserId == userId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        await db.Users.Where(u => u.Id == userId && u.DeletionRequestedAt != null).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        await audit.WriteAsync(new AuditEvent(AuditEventTypes.AccountPurged, AuditOutcome.Success, userId), ct).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Hesap kalıcı silme başarısız; sonraki turda yeniden denenecek")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>Kalıcı silme turu; birden fazla örnekte çalışması zararsızdır (silmeler idempotent).</summary>
internal sealed partial class AccountPurgeWorker(
    IServiceScopeFactory scopes, IOptions<AccountPurgeOptions> options, TimeProvider time, ILogger<AccountPurgeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.Value.SweepInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    var purged = await scope.ServiceProvider.GetRequiredService<AccountPurgeService>().PurgeDueAsync(stoppingToken).ConfigureAwait(false);
                    if (purged > 0)
                    {
                        LogPurged(logger, purged);
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} hesap kalıcı silindi")]
    private static partial void LogPurged(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Kalıcı silme turu başarısız")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
