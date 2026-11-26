using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Platform.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class PlatformDbContextFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, PlatformDbContext.Schema)
            .Options);
}
