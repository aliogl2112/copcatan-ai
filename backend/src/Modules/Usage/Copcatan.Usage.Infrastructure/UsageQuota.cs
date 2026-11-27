using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.BuildingBlocks.Usage;
using Copcatan.Usage.Domain;
using Copcatan.Usage.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Copcatan.Usage.Infrastructure;

/// <summary>
/// İki sınır (ADR-035): (1) günlük adil kullanım, Redis'te UTC gün başına birim sayacı (Lua ile atomik; Redis yoksa açık
/// kalır, ADR-016); (2) plan havuzu, SQL'de koşullu atomik <c>UPDATE</c> (kalıcı; veritabanı yoksa istek başarısız olur).
/// Analiz = N birim, ton düzeltme = 1 birim (N = RefinesPerAnalysis). Havuz reddinde günlük ayırma geri alınır.
/// </summary>
internal sealed partial class UsageQuota(
    IConnectionMultiplexer redis,
    IServiceScopeFactory scopes,
    IOptionsMonitor<UsageQuotaOptions> options,
    TimeProvider time,
    ILogger<UsageQuota> logger) : IUsageQuota
{
    private const string Script = """
        local c = redis.call('INCRBY', KEYS[1], ARGV[1])
        if c == tonumber(ARGV[1]) then redis.call('PEXPIRE', KEYS[1], ARGV[3]) end
        if c > tonumber(ARGV[2]) then redis.call('DECRBY', KEYS[1], ARGV[1]); return 0 end
        return 1
        """;

    public async Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, Entitlement entitlement, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entitlement);
        var o = options.CurrentValue;
        var units = kind == UsageKind.Analysis ? o.RefinesPerAnalysis : 1;
        var now = time.GetUtcNow();

        var daily = await ReserveDailyAsync(userId, units, o, now, cancellationToken).ConfigureAwait(false);
        if (!daily.Allowed || entitlement.PoolId is not { } poolId)
        {
            return daily;
        }

        var poolEnd = entitlement.PoolEndsAt ?? now;
        var limitUnits = (long)entitlement.PoolAnalysisLimit * o.RefinesPerAnalysis;
        bool reserved;
        try
        {
            reserved = await ReservePoolAsync(poolId, userId, poolEnd, units, limitUnits, now, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await RefundDailyAsync(daily.DailyKey, daily.DailyUnits).ConfigureAwait(false);
            throw;
        }

        if (!reserved)
        {
            await RefundDailyAsync(daily.DailyKey, daily.DailyUnits).ConfigureAwait(false);
            return QuotaReservation.Denied(QuotaDenial.Plan, poolEnd > now ? poolEnd - now : TimeSpan.FromHours(1));
        }

        return daily with { PoolId = poolId, PoolUnits = units };
    }

    public async Task RefundAsync(QuotaReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Allowed)
        {
            return;
        }

        await RefundDailyAsync(reservation.DailyKey, reservation.DailyUnits).ConfigureAwait(false);
        if (reservation.PoolId is { } poolId && reservation.PoolUnits > 0)
        {
            var units = reservation.PoolUnits;
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var db = scope.ServiceProvider.GetRequiredService<UsageDbContext>();
                await db.QuotaPools
                    .Where(p => p.PoolId == poolId && p.UsedUnits >= units)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.UsedUnits, p => p.UsedUnits - units), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    public async Task<int> GetPoolUnitsAsync(string poolId, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<UsageDbContext>();
            return await db.QuotaPools.AsNoTracking().Where(p => p.PoolId == poolId).Select(p => p.UsedUnits)
                .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<QuotaReservation> ReserveDailyAsync(Guid userId, int units, UsageQuotaOptions o, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var limit = (long)o.DailyAnalysisLimit * o.RefinesPerAnalysis;
        var nextDay = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        var user = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N"))).AsSpan(0, 16));
        var key = $"quota:{now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}:{user}";
        try
        {
            var ttl = (long)(nextDay - now + TimeSpan.FromHours(1)).TotalMilliseconds;
            var ok = (long)(await redis.GetDatabase().ScriptEvaluateAsync(Script, [key], [units, limit, ttl]).WaitAsync(cancellationToken).ConfigureAwait(false));
            return ok == 1
                ? new QuotaReservation(true, QuotaDenial.None, TimeSpan.Zero, key, units, null, 0)
                : QuotaReservation.Denied(QuotaDenial.Daily, nextDay - now);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogStoreUnavailable(logger, ex);
            return QuotaReservation.Unlimited;
        }
    }

    private async Task<bool> ReservePoolAsync(
        string poolId, Guid userId, DateTimeOffset endsAt, int units, long limitUnits, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (units > limitUnits)
        {
            return false;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<UsageDbContext>();
            for (var attempt = 0; attempt < 2; attempt++)
            {
                // Tek ifadede koşullu artış: eşzamanlı isteklerde limit aşılmaz (satır kilidi).
                var updated = await db.QuotaPools
                    .Where(p => p.PoolId == poolId && p.UserId == userId && p.UsedUnits + units <= limitUnits)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(p => p.UsedUnits, p => p.UsedUnits + units).SetProperty(p => p.UpdatedAt, now),
                        cancellationToken)
                    .ConfigureAwait(false);
                if (updated == 1)
                {
                    return true;
                }

                if (attempt > 0 || await db.QuotaPools.AsNoTracking().AnyAsync(p => p.PoolId == poolId, cancellationToken).ConfigureAwait(false))
                {
                    return false;
                }

                db.QuotaPools.Add(QuotaPool.Open(poolId, userId, endsAt, now));
                try
                {
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (DbUpdateException)
                {
                    // Eşzamanlı istek havuzu açtı; artışı yeniden dene.
                }

                db.ChangeTracker.Clear();
            }

            return false;
        }
    }

    private async Task RefundDailyAsync(string key, int units)
    {
        if (units == 0 || key.Length == 0)
        {
            return;
        }

        try
        {
            await redis.GetDatabase().StringDecrementAsync(key, units).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogStoreUnavailable(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kota deposuna erişilemedi; istek sınırsız geçirildi")]
    private static partial void LogStoreUnavailable(ILogger logger, Exception exception);
}
