using Copcatan.BuildingBlocks.Credits;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

internal sealed class CreditPricing(IOptionsMonitor<CreditOptions> options) : ICreditPricing
{
    public int AnalyzeCost => options.CurrentValue.Costs.Analyze;

    public int RefineCost(int refinesUsed) =>
        refinesUsed < options.CurrentValue.FreeRefinesPerAnalysis ? 0 : options.CurrentValue.Costs.Refine;

    public int? ProfileCost(int screens) => options.CurrentValue.ProfileCost(screens);

    public int MaxProfileScreens => options.CurrentValue.MaxProfileScreens;
}
