using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Security.Tokens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Copcatan.BuildingBlocks.Security.RateLimiting;

/// <summary>Sınırın uygulandığı boyut (§8: kullanıcı/IP/cihaz).</summary>
public enum RateLimitDimension
{
    Ip = 1,
    Device = 2,
    User = 3,
}

public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    /// <summary>Politika adı → pencere başına izin. Kod içindeki varsayılanlar config ile ezilebilir.</summary>
    public IDictionary<string, RateLimitPolicyOptions> Policies { get; } = new Dictionary<string, RateLimitPolicyOptions>(StringComparer.Ordinal);
}

public sealed class RateLimitPolicyOptions
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }
}

/// <summary>Uca bağlanan sınır: politika + boyutlar. Bir uçta birden çok olabilir.</summary>
public sealed record RateLimitMetadata(string Policy, IReadOnlyList<RateLimitDimension> Dimensions);

public sealed record RateLimitDecision(bool Allowed, TimeSpan RetryAfter);

/// <summary>Sayaç deposu. Varsayılan Redis sabit pencere (tüm örnekler arasında paylaşılır).</summary>
public interface IRateLimitStore
{
    Task<RateLimitDecision> HitAsync(string key, int permitLimit, TimeSpan window, CancellationToken cancellationToken);
}

internal sealed class RedisRateLimitStore(IConnectionMultiplexer redis) : IRateLimitStore
{
    // INCR + ilk vuruşta PEXPIRE atomik; TTL'yi Retry-After için döner.
    private const string Script = """
        local c = redis.call('INCR', KEYS[1])
        if c == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[1]) end
        local ttl = redis.call('PTTL', KEYS[1])
        if ttl < 0 then redis.call('PEXPIRE', KEYS[1], ARGV[1]); ttl = tonumber(ARGV[1]) end
        return {c, ttl}
        """;

    public async Task<RateLimitDecision> HitAsync(string key, int permitLimit, TimeSpan window, CancellationToken cancellationToken)
    {
        var result = (RedisResult[]?)await redis.GetDatabase()
            .ScriptEvaluateAsync(Script, [key], [(long)window.TotalMilliseconds])
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
        var count = (long)result![0];
        var ttl = TimeSpan.FromMilliseconds((long)result[1]);
        return new RateLimitDecision(count <= permitLimit, count <= permitLimit ? TimeSpan.Zero : ttl);
    }
}

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string AuthDevice = "auth-device";
    public const string User = "user";

    /// <summary>Analiz: dakikada 6 (§5); kullanıcı ve cihaz boyutunda ayrı sayılır.</summary>
    public const string SuggestAnalyze = "suggest-analyze";

    /// <summary>Ton düzeltme: analizden daha gevşek (§4.7).</summary>
    public const string SuggestRefine = "suggest-refine";

    /// <summary>Profil "Ekran ekle": not çıkarımı ucuz ve hak düşürmez, yine de otomasyona karşı sınırlı (ADR-039).</summary>
    public const string SuggestProfileNotes = "suggest-profile-notes";

    /// <summary>Abonelik doğrulama ve geri yükleme (Play Developer API kotasını korur).</summary>
    public const string Billing = "billing";

    /// <summary>Veri dışa aktarma (ADR-050): tüm modülleri okuyan pahalı uç, saatte birkaç kez yeter.</summary>
    public const string DataExport = "data-export";

    internal static readonly Dictionary<string, RateLimitPolicyOptions> Defaults = new(StringComparer.Ordinal)
    {
        [Auth] = new() { PermitLimit = 30, WindowSeconds = 60 },
        [AuthDevice] = new() { PermitLimit = 10, WindowSeconds = 60 },
        [User] = new() { PermitLimit = 120, WindowSeconds = 60 },
        [SuggestAnalyze] = new() { PermitLimit = 6, WindowSeconds = 60 },
        [SuggestRefine] = new() { PermitLimit = 30, WindowSeconds = 60 },
        [SuggestProfileNotes] = new() { PermitLimit = 30, WindowSeconds = 60 },
        [Billing] = new() { PermitLimit = 10, WindowSeconds = 60 },
        [DataExport] = new() { PermitLimit = 3, WindowSeconds = 3600 },
    };
}

public static class RateLimitingSetup
{
    public static IServiceCollection AddCopcatanRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitOptions>()
            .Configure(o =>
            {
                foreach (var (name, policy) in RateLimitPolicies.Defaults)
                {
                    o.Policies[name] = new RateLimitPolicyOptions { PermitLimit = policy.PermitLimit, WindowSeconds = policy.WindowSeconds };
                }
            })
            .Bind(configuration.GetSection(RateLimitOptions.SectionName))
            .Validate(o => o.Policies.Values.All(p => p.PermitLimit > 0 && p.WindowSeconds is > 0 and <= 86_400), "RateLimiting politikaları geçersiz.")
            .ValidateOnStart();
        services.AddSingleton<IRateLimitStore, RedisRateLimitStore>();
        return services;
    }

    /// <summary>Uca sınır ekler; politika adı <see cref="RateLimitOptions.Policies"/> içinde olmalı.</summary>
    public static TBuilder RequireRateLimit<TBuilder>(this TBuilder builder, string policy, params RateLimitDimension[] dimensions)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(new RateLimitMetadata(policy, dimensions));
        return builder;
    }

    /// <summary>Kimlik doğrulamadan sonra, yetkilendirmeden ve Play Integrity'den önce çalışır (dış çağrı kotasını korur).</summary>
    public static IApplicationBuilder UseCopcatanRateLimiting(this IApplicationBuilder app) => app.UseMiddleware<RateLimitMiddleware>();
}

internal sealed partial class RateLimitMiddleware(RequestDelegate next, IRateLimitStore store, IOptionsMonitor<RateLimitOptions> options, ILogger<RateLimitMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var limits = context.GetEndpoint()?.Metadata.GetOrderedMetadata<RateLimitMetadata>();
        if (limits is null || limits.Count == 0 || !options.CurrentValue.Enabled)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        foreach (var limit in limits)
        {
            var policy = options.CurrentValue.Policies.TryGetValue(limit.Policy, out var p)
                ? p
                : throw new InvalidOperationException($"Rate limit politikası '{limit.Policy}' tanımlı değil.");
            foreach (var dimension in limit.Dimensions)
            {
                var partition = Partition(context, dimension);
                if (partition is null)
                {
                    continue;
                }

                var key = $"rl:{limit.Policy}:{dimension.ToString().ToLowerInvariant()}:{partition}";
                RateLimitDecision decision;
                try
                {
                    decision = await store.HitAsync(key, policy.PermitLimit, TimeSpan.FromSeconds(policy.WindowSeconds), context.RequestAborted).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is RedisException or TimeoutException)
                {
                    // Redis yoksa açık kalır (ADR-016); nonce/replay kontrolleri yine kapalı başarısız olur.
                    LogStoreUnavailable(logger, ex);
                    continue;
                }

                if (!decision.Allowed)
                {
                    LogLimited(logger, limit.Policy, dimension);
                    var retryAfter = Math.Max(1, (int)Math.Ceiling(decision.RetryAfter.TotalSeconds));
                    context.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
                    await ApiProblem.WriteAsync(context, StatusCodes.Status429TooManyRequests, "rate_limited").ConfigureAwait(false);
                    return;
                }
            }
        }

        await next(context).ConfigureAwait(false);
    }

    /// <summary>Değer anahtara özet olarak girer; Redis'te IP veya cihaz kimliği açık durmaz.</summary>
    private static string? Partition(HttpContext context, RateLimitDimension dimension)
    {
        var raw = dimension switch
        {
            RateLimitDimension.Ip => context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            RateLimitDimension.Device => context.User.FindFirstValue(CopcatanClaims.DeviceId)
                ?? (DeviceIdHeader.TryRead(context, out var device) ? device : null),
            RateLimitDimension.User => context.User.FindFirstValue(CopcatanClaims.Subject),
            _ => null,
        };
        return raw is null ? null : Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(raw)), 0, 16);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rate limit deposuna erişilemedi; istek sınırsız geçirildi")]
    private static partial void LogStoreUnavailable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rate limit aşıldı: {Policy}/{Dimension}")]
    private static partial void LogLimited(ILogger logger, string policy, RateLimitDimension dimension);
}
