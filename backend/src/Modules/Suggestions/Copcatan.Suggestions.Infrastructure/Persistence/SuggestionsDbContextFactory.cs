using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Copcatan.Suggestions.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` tasarım zamanı içindir; bağlantı açmaz (ADR-009).</summary>
public sealed class SuggestionsDbContextFactory : IDesignTimeDbContextFactory<SuggestionsDbContext>
{
    public SuggestionsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SuggestionsDbContext>()
            .UseModuleSqlServer(SqlServerModuleOptions.DesignTimeConnectionString, SuggestionsDbContext.Schema)
            .Options);
}
