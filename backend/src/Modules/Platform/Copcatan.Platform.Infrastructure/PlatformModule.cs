using System.Diagnostics;
using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Configuration;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Platform.Domain;
using Copcatan.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Copcatan.Platform.Infrastructure;

/// <summary>Modüller arası platform verisi: denetim kaydı ve uzaktan yapılandırma (ADR-015).</summary>
public sealed class PlatformModule : IModule
{
    public string Name => "Platform";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PlatformDbContext>(PlatformDbContext.Schema);
        services.AddMemoryCache();
        services.AddScoped<IAuditLog, AuditLogWriter>();
        services.AddScoped<IAppConfig, AppConfigStore>();
    }
}

internal sealed partial class AuditLogWriter(PlatformDbContext db, TimeProvider time, ILogger<AuditLogWriter> logger) : IAuditLog
{
    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        var entry = AuditLogEntry.Create(
            auditEvent.Type,
            (byte)auditEvent.Outcome,
            auditEvent.UserId,
            auditEvent.DeviceId,
            auditEvent.Reason,
            Activity.Current?.TraceId.ToHexString(),
            time.GetUtcNow());
        db.AuditLogs.Add(entry);
        try
        {
            // İstek iptal edilse de denetim kaydı yazılır.
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (DbUpdateException ex)
        {
            // Denetim yazılamazsa istek düşmez; olay türüyle Error loglanır, alarm buna bağlanır.
            LogWriteFailed(logger, auditEvent.Type, ex);
        }
        finally
        {
            db.Entry(entry).State = EntityState.Detached;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Denetim kaydı yazılamadı: {EventType}")]
    private static partial void LogWriteFailed(ILogger logger, string eventType, Exception exception);
}

internal sealed class AppConfigStore(PlatformDbContext db, IMemoryCache cache, TimeProvider time) : IAppConfig
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey(key), out string? cached))
        {
            return cached;
        }

        var value = await db.AppConfig.AsNoTracking()
            .Where(x => x.Key == key)
            .Select(x => x.Value)
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        cache.Set(CacheKey(key), value, CacheDuration);
        return value;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken)
    {
        var entry = await db.AppConfig.SingleOrDefaultAsync(x => x.Key == key, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            db.AppConfig.Add(AppConfigEntry.Create(key, value, time.GetUtcNow()));
        }
        else
        {
            entry.Update(value, time.GetUtcNow());
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        cache.Remove(CacheKey(key));
    }

    private static string CacheKey(string key) => "appconfig:" + key;
}
