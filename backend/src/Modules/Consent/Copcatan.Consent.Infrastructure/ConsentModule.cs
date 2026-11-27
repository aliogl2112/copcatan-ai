using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Consent.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Consent.Infrastructure;

public sealed class ConsentModule : IModule
{
    public string Name => "Consent";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ConsentDbContext>(ConsentDbContext.Schema);
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataEraser, ConsentEraser>();
    }
}
