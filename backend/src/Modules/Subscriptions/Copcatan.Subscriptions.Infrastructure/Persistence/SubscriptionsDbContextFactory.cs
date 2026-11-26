using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Subscriptions.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class SubscriptionsDbContextFactory : IDesignTimeDbContextFactory<SubscriptionsDbContext>
{
    public SubscriptionsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SubscriptionsDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, SubscriptionsDbContext.Schema)
            .Options);
}
