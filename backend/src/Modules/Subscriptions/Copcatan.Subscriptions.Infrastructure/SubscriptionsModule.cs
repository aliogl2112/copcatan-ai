using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Messaging;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Endpoints;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Subscriptions.Infrastructure;

/// <summary>
/// Ödeme modülü: mesaj hakkı defteri, Play tüketilebilir ürün doğrulama, RTDN (ADR-038). Modül/şema adı F6 aboneliğinden
/// kalır (yeniden adlandırma gereksiz göç maliyeti); kullanılmayan abonelik tablosu silme onayı bekler.
/// </summary>
public sealed class SubscriptionsModule : IModule
{
    public string Name => "Subscriptions";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SubscriptionsDbContext>(SubscriptionsDbContext.Schema);
        services.AddOptions<CreditOptions>()
            .Bind(configuration.GetSection(CreditOptions.SectionName))
            .Validate(o => o.IsValid(), "Credits ayarları geçersiz (paketler, maliyetler, profil kademeleri).")
            .ValidateOnStart();
        services.AddSingleton<CreditWallet>();
        services.AddSingleton<ICreditWallet>(sp => sp.GetRequiredService<CreditWallet>());
        services.AddSingleton<ICreditPricing, CreditPricing>();
        services.AddScoped<PurchaseService>();
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataExporter, Export.CreditsExporter>();
        services.AddSingleton<IPlayDeveloperApi, GooglePlayDeveloperApi>();
        services.AddHttpClient(GooglePubSubSigningKeyProvider.HttpClientName);
        services.AddSingleton<IPubSubSigningKeyProvider, GooglePubSubSigningKeyProvider>();
        services.AddSingleton<PubSubPushVerifier>();
        services.AddHostedService<ConsumeWorker>();
        services.AddOutbox<SubscriptionsDbContext>(configuration);
        services.AddScoped<IOutboxMessageHandler, PurchaseVoidedHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => CreditsEndpoints.Map(endpoints);
}
