using Microsoft.EntityFrameworkCore;

namespace Copcatan.BuildingBlocks.Persistence;

public static class SqlServerModuleOptions
{
    /// <summary>Tasarım zamanı (migration üretimi) bağlantı dizesi. Bağlantı açılmaz, sır içermez.</summary>
    public const string DesignTimeConnectionString =
        "Server=(local);Database=Copcatan;Integrated Security=true;TrustServerCertificate=true";

    /// <summary>
    /// Modül için SQL Server ayarı: migration geçmişi modül şemasında, geçici hatalarda yeniden deneme.
    /// Hassas veri loglaması bilerek hiç açılmaz (ADR-010).
    /// </summary>
    public static TBuilder UseModuleSqlServer<TBuilder>(
        this TBuilder options,
        string connectionString,
        string schema,
        int maxRetryCount = 5,
        int commandTimeoutSeconds = 30)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(options);
        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsHistoryTable("__EFMigrationsHistory", schema);
            sql.CommandTimeout(commandTimeoutSeconds);
            if (maxRetryCount > 0)
            {
                sql.EnableRetryOnFailure(maxRetryCount);
            }
        });
        return options;
    }
}
