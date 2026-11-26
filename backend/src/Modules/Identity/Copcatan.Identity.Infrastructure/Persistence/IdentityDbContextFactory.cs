using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Identity.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, IdentityDbContext.Schema)
            .Options);
}
