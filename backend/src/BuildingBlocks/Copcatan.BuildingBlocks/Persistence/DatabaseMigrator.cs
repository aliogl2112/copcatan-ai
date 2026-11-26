using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Copcatan.BuildingBlocks.Persistence;

/// <summary>Kayıtlı modül DbContext tipi; migration çalıştırıcı bu listeyi kullanır.</summary>
public sealed record ModuleDbContextRegistration(Type ContextType);

/// <summary>
/// Tüm modüllerin migration'larını sırayla uygular. Uygulama açılışında çağrılmaz;
/// ayrı iş olarak <c>dotnet Copcatan.Api.dll migrate</c> ile migration kullanıcısının bağlantısıyla çalışır (ADR-009).
/// </summary>
public sealed partial class DatabaseMigrator(IServiceScopeFactory scopeFactory, ILogger<DatabaseMigrator> logger)
{
    public async Task MigrateAllAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        foreach (var registration in scope.ServiceProvider.GetServices<ModuleDbContextRegistration>())
        {
            var context = (DbContext)scope.ServiceProvider.GetRequiredService(registration.ContextType);
            LogMigrating(registration.ContextType.Name);
            await context.Database.MigrateAsync(cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Migration uygulanıyor: {DbContext}")]
    private partial void LogMigrating(string dbContext);
}
