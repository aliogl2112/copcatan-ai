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
/// Günlük üretim sayacı (ADR-038): Redis'te UTC gün başına birim sayacı, Lua ile atomik; analiz = N birim, ton düzeltme = 1 birim
/// (N = RefinesPerAnalysis). Redis yoksa açık kalır (ADR-016); asıl ücretlendirme mesaj hakkı defterindedir (ADR-038).
/// </summary>
internal sealed partial class UsageQuota(
    IConnectionMultiplexer redis, IOptionsMonitor<UsageQuotaOptions> options, TimeProvider time, ILogger<UsageQuota> logger) : IUsageQuota
{
    private const string Script = """
        local c = redis.call('INCRBY', KEYS[1], ARGV[1])
        if c == tonumber(ARGV[1]) then redis.call('PEXPIRE', KEYS[1], ARGV[3]) end
        if tonumber(ARGV[2]) > 0 and c > tonumber(ARGV[2]) then redis.call('DECRBY', KEYS[1], ARGV[1]); return -1 end
        return c
        """;

    public async Task<QuotaReservation> TryReserveAsync(Guid userId, UsageKind kind, int? dailyAnalysisLimit, CancellationToken cancellationToken)
    {
        var o = options.CurrentValue;
        var units = kind == UsageKind.Analysis ? o.RefinesPerAnalysis : 1;
        var limit = dailyAnalysisLimit is { } l ? (long)l * o.RefinesPerAnalysis : 0;
        var now = time.GetUtcNow();
        var nextDay = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        var user = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(userId.ToString("N"))).AsSpan(0, 16));
        var key = $"quota:{now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}:{user}";
        try
        {
            var ttl = (long)(nextDay - now + TimeSpan.FromHours(1)).TotalMilliseconds;
            var count = (long)(await redis.GetDatabase().ScriptEvaluateAsync(Script, [key], [units, limit, ttl]).WaitAsync(cancellationToken).ConfigureAwait(false));
            if (count < 0)
            {
                return new QuotaReservation(false, key, 0, nextDay - now);
            }

            var alert = (long)o.AlertDailyAnalyses * o.RefinesPerAnalysis;
            if (alert > 0 && count >= alert && count - units < alert)
            {
                LogHighUsage(logger, o.AlertDailyAnalyses);
            }

            return new QuotaReservation(true, key, units, TimeSpan.Zero);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Yüksek kullanım: bir kullanıcı bugün {Threshold} analiz eşdeğerini geçti (engellenmedi)")]
    private static partial void LogHighUsage(ILogger logger, int threshold);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kota deposuna erişilemedi; istek sınırsız geçirildi")]
    private static partial void LogStoreUnavailable(ILogger logger, Exception exception);
}
