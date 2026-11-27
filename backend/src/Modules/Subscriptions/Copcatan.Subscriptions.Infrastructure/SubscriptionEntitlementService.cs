using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure;

/// <summary>
/// Premium yetkisi: deneme, aktif, grace period veya süresi bitmemiş iptal (<see cref="Subscription.GrantsEntitlement"/>).
/// Plan havuzu limiti yapılandırmadan okunur (ADR-035); tanımı kaldırılmış plan 0 limitle döner (havuz reddeder).
/// </summary>
internal sealed class SubscriptionEntitlementService(SubscriptionsDbContext db, IOptionsMonitor<SubscriptionOptions> options, TimeProvider time)
    : IEntitlementService
{
    public async Task<Entitlement> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var subscription = await FindActiveAsync(db, userId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return subscription is null ? Entitlement.None : For(subscription, options.CurrentValue);
    }

    internal static Task<Subscription?> FindActiveAsync(SubscriptionsDbContext db, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Subscriptions.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExpiresAt > now
                && (s.State == SubscriptionState.InTrial || s.State == SubscriptionState.Active
                    || s.State == SubscriptionState.InGracePeriod || s.State == SubscriptionState.Canceled))
            .OrderByDescending(s => s.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);

    internal static Entitlement For(Subscription subscription, SubscriptionOptions o)
    {
        if (subscription.IsTrialPhase)
        {
            return new Entitlement(true, subscription.BasePlanId, true, subscription.QuotaPoolId(), o.Trial.AnalysisLimit, subscription.ExpiresAt);
        }

        if (!o.Plans.TryGetValue(subscription.BasePlanId, out var plan))
        {
            return new Entitlement(true, subscription.BasePlanId, false, subscription.QuotaPoolId(), 0, subscription.ExpiresAt);
        }

        var end = PlanPeriods.Add(subscription.QuotaPeriodStart, plan.Period, 1);
        return new Entitlement(true, subscription.BasePlanId, false, subscription.QuotaPoolId(), plan.AnalysisLimit, end);
    }
}
