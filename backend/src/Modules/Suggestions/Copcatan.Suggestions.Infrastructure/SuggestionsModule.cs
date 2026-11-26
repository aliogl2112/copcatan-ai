using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Suggestions.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Suggestions.Infrastructure;

public sealed class SuggestionsModule : IModule
{
    public string Name => "Suggestions";

    public void Register(IServiceCollection services, IConfiguration configuration) =>
        services.AddModuleDbContext<SuggestionsDbContext>(SuggestionsDbContext.Schema);
}
