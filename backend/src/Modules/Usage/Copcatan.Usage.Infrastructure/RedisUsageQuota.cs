using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Usage;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Copcatan.Usage.Infrastructure;

/// <summary>
/// Günlük kota Redis'te (§5), UTC gün başına birim sayacı: analiz = N birim, ton düzeltme = 1 birim (N = RefinesPerAnalysis).
/// Ayırma atomik (Lua); limit aşılırsa geri alınır. Redis yoksa açık kalır (rate limit ile aynı, ADR-016).
/// </summary>
internal sealed partial class RedisUsageQuota(
    IConnectionMultiplexer redis, IOptionsMonitor<UsageQuotaOptions> options, TimeProvider time, ILogger<RedisUsageQuota> logger) : IUsageQuota
{
    private const string Script = """
        local c = redis.call('INCRBY', KEYS[1], ARGV[1])
        if c == tonumber(ARGV[1]) then redis.call('PEXPIRE', KEYS[1], ARGV[3]) end
        if c > tonumber(ARGV[2]) then redis.call('DECRBY', KEYS[1], ARGV[1]); return 0 end
        return 1
        """;

    public async Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, CancellationToken cancellationToken)
    {
        var o = options.CurrentValue;
        var units = kind == UsageKind.Analysis ? o.RefinesPerAnalysis : 1;
        var limit = (long)o.DailyAnalysisLimit * o.RefinesPerAnalysis;
        var now = time.GetUtcNow();
        var nextDay = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        var user = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N"))).AsSpan(0, 16));
        var key = $"quota:{now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}:{user}";
        try
        {
            var ttl = (long)(nextDay - now + TimeSpan.FromHours(1)).TotalMilliseconds;
            var ok = (long)(await redis.GetDatabase().ScriptEvaluateAsync(Script, [key], [units, limit, ttl]).WaitAsync(cancellationToken).ConfigureAwait(false));
            return ok == 1 ? new QuotaReservation(true, key, units, TimeSpan.Zero) : new QuotaReservation(false, key, 0, nextDay - now);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogStoreUnavailable(logger, ex);
            return QuotaReservation.Unlimited;
        }
    }

    public async Task RefundAsync(QuotaReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Allowed || reservation.Units == 0)
        {
            return;
        }

        try
        {
            await redis.GetDatabase().StringDecrementAsync(reservation.Key, reservation.Units).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogStoreUnavailable(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kota deposuna erişilemedi; istek sınırsız geçirildi")]
    private static partial void LogStoreUnavailable(ILogger logger, Exception exception);
}
