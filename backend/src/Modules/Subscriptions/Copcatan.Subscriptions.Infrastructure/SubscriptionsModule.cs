using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Endpoints;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Subscriptions.Infrastructure;

public sealed class SubscriptionsModule : IModule
{
    public string Name => "Subscriptions";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddModuleDbContext<SubscriptionsDbContext>(SubscriptionsDbContext.Schema);
        services.AddOptions<SubscriptionOptions>()
            .Bind(configuration.GetSection(SubscriptionOptions.SectionName))
            .Validate(o => o.IsValid(), "Subscriptions ayarları geçersiz (ürün, plan kotaları, deneme).")
            .ValidateOnStart();
        services.AddScoped<IEntitlementService, SubscriptionEntitlementService>();
        services.AddScoped<SubscriptionService>();
        services.AddSingleton<IPlayDeveloperApi, GooglePlayDeveloperApi>();
        services.AddHttpClient(GooglePubSubSigningKeyProvider.HttpClientName);
        services.AddSingleton<IPubSubSigningKeyProvider, GooglePubSubSigningKeyProvider>();
        services.AddSingleton<PubSubPushVerifier>();
        services.AddHostedService<AcknowledgeWorker>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => SubscriptionsEndpoints.Map(endpoints);
}
