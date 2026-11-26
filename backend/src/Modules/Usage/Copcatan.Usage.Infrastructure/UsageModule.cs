using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Usage.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Usage.Infrastructure;

public sealed class UsageModule : IModule
{
    public string Name => "Usage";

    public void Register(IServiceCollection services, IConfiguration configuration) =>
        services.AddModuleDbContext<UsageDbContext>(UsageDbContext.Schema);
}
