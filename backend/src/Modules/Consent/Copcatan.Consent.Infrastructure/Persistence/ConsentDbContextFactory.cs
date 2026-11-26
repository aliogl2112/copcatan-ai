using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Consent.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class ConsentDbContextFactory : IDesignTimeDbContextFactory<ConsentDbContext>
{
    public ConsentDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ConsentDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, ConsentDbContext.Schema)
            .Options);
}
