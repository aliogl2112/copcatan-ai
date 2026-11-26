using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Usage.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class UsageDbContextFactory : IDesignTimeDbContextFactory<UsageDbContext>
{
    public UsageDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<UsageDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, UsageDbContext.Schema)
            .Options);
}
