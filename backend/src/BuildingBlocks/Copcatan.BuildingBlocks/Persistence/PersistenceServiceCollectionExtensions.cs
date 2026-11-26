using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    private static readonly TimeSpan ReadinessTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Ortak veritabanı ayarlarını ve migration çalıştırıcıyı kaydeder. Bağlantı dizesi yoksa uygulama açılmaz.</summary>
    public static IServiceCollection AddCopcatanDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Configure(o => o.ConnectionString =
                configuration.GetConnectionString(DatabaseOptions.ConnectionStringName) ?? string.Empty)
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString),
                $"ConnectionStrings:{DatabaseOptions.ConnectionStringName} tanımlı değil.")
            .Validate(o => o.MaxRetryCount is >= 0 and <= 10, "Database:MaxRetryCount 0-10 olmalı.")
            .Validate(o => o.CommandTimeoutSeconds is >= 1 and <= 300, "Database:CommandTimeoutSeconds 1-300 olmalı.")
            .ValidateOnStart();

        services.AddSingleton<DatabaseMigrator>();
        services.AddHealthChecks();
        services.PostConfigure<HealthCheckServiceOptions>(o =>
        {
            foreach (var registration in o.Registrations.Where(r => r.Tags.Contains(HealthTags.Ready)))
            {
                registration.Timeout = ReadinessTimeout;
            }
        });
        return services;
    }

    /// <summary>Modül DbContext'ini, readiness kontrolünü ve migration kaydını ekler.</summary>
    public static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string schema)
        where TContext : ModuleDbContext
    {
        services.AddDbContext<TContext>((sp, options) =>
        {
            var db = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;
            options.UseModuleSqlServer(db.ConnectionString, schema, db.MaxRetryCount, db.CommandTimeoutSeconds);
        });
        services.AddSingleton(new ModuleDbContextRegistration(typeof(TContext)));
        services.AddHealthChecks().AddDbContextCheck<TContext>($"sql-{schema}", tags: [HealthTags.Ready]);
        return services;
    }
}
