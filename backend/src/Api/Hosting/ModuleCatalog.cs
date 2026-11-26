using Copcatan.BuildingBlocks;
using Copcatan.Consent.Infrastructure;
using Copcatan.Identity.Infrastructure;
using Copcatan.Platform.Infrastructure;
using Copcatan.Subscriptions.Infrastructure;
using Copcatan.Suggestions.Infrastructure;
using Copcatan.Usage.Infrastructure;

namespace Copcatan.Api.Hosting;

/// <summary>API'ye bağlı modüller (ADR-004).</summary>
internal static class ModuleCatalog
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new IdentityModule(),
        new SubscriptionsModule(),
        new SuggestionsModule(),
        new UsageModule(),
        new ConsentModule(),
        new PlatformModule(),
    ];
}
