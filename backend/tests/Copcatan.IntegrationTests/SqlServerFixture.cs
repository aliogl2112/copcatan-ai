using Copcatan.BuildingBlocks.Persistence;
using Copcatan.IntegrationTests;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace Copcatan.IntegrationTests;

/// <summary>Tüm koşu için tek SQL Server 2025 ve Redis konteyneri; migration'lar bir kez uygulanır (ADR-012).</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    /// <summary>docs/versions.md ile uyumlu sabit etiketler.</summary>
    public const string Image = "mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04";

    public const string RedisImage = "redis:8.12.0-alpine";

    private readonly MsSqlContainer _container = new MsSqlBuilder(Image).Build();
    private readonly RedisContainer _redis = new RedisBuilder(RedisImage).Build();

    public ApiFactory Factory { get; private set; } = null!;

    public string SqlConnectionString { get; private set; } = string.Empty;

    public string RedisConnectionString => _redis.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_container.StartAsync(), _redis.StartAsync());
        SqlConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "Copcatan",
        }.ConnectionString;
        Factory = new ApiFactory(SqlConnectionString, RedisConnectionString);
        await Factory.Services.GetRequiredService<DatabaseMigrator>().MigrateAllAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await _container.DisposeAsync();
        await _redis.DisposeAsync();
    }
}
