using Copcatan.BuildingBlocks.Persistence;
using Copcatan.IntegrationTests;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace Copcatan.IntegrationTests;

/// <summary>Tüm koşu için tek SQL Server 2025 konteyneri; migration'lar bir kez uygulanır (ADR-012).</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    /// <summary>docs/versions.md ile uyumlu sabit etiket.</summary>
    public const string Image = "mcr.microsoft.com/mssql/server:2025-CU11-ubuntu-24.04";

    private readonly MsSqlContainer _container = new MsSqlBuilder(Image).Build();

    public ApiFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        var connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "Copcatan",
        }.ConnectionString;
        Factory = new ApiFactory(connectionString);
        await Factory.Services.GetRequiredService<DatabaseMigrator>().MigrateAllAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}
