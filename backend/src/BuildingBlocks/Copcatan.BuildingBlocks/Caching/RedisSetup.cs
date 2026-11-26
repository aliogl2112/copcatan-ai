using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Copcatan.BuildingBlocks.Caching;

/// <summary>Redis: rate limit, nonce/replay deposu (§5, ADR-016). Bağlantı dizesi yoksa uygulama açılmaz.</summary>
public static class RedisSetup
{
    public const string ConnectionStringName = "Redis";

    public static IServiceCollection AddCopcatanRedis(this IServiceCollection services, IConfiguration configuration)
    {
        // migrate komutu Redis'e ihtiyaç duymaz: doğrulama kayıtta değil, uygulama açılışında yapılır.
        services.AddOptions<RedisOptions>()
            .Configure(o => o.ConnectionString = configuration.GetConnectionString(ConnectionStringName) ?? string.Empty)
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), $"ConnectionStrings:{ConnectionStringName} tanımlı değil.")
            .ValidateOnStart();

        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var options = ConfigurationOptions.Parse(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<RedisOptions>>().Value.ConnectionString);
            // Redis geçici olarak yoksa uygulama açılır; readiness 503 döner, istekler yeniden bağlanır.
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 5000;
            options.SyncTimeout = 2000;
            options.AsyncTimeout = 2000;
            return ConnectionMultiplexer.Connect(options);
        });
        services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis", tags: [HealthTags.Ready]);
        return services;
    }
}

public sealed class RedisOptions
{
    public string ConnectionString { get; set; } = string.Empty;
}

internal sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await redis.GetDatabase().PingAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("Redis erişilemiyor.");
        }
    }
}
