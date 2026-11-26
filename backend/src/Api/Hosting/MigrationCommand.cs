using Copcatan.BuildingBlocks.Persistence;

namespace Copcatan.Api.Hosting;

/// <summary><c>migrate</c> komutu: tüm modül migration'larını uygular, hatayı redakte edilmiş logla bildirir (ADR-009).</summary>
internal static partial class MigrationCommand
{
    public static async Task<int> RunAsync(WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(MigrationCommand));
        try
        {
            await app.Services.GetRequiredService<DatabaseMigrator>().MigrateAllAsync(app.Lifetime.ApplicationStopping);
            LogCompleted(logger);
            return 0;
        }
#pragma warning disable CA1031 // Komut sınırı: her hata loglanıp çıkış kodu 1 döner
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(logger, ex);
            return 1;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Migration tamamlandı")]
    private static partial void LogCompleted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Migration başarısız")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
