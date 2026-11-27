using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Subscriptions.Infrastructure;

public sealed class SubscriptionsModule : IModule
{
    public string Name => "Subscriptions";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SubscriptionsDbContext>(SubscriptionsDbContext.Schema);
        services.AddScoped<IEntitlementService, SubscriptionEntitlementService>();
    }
}
