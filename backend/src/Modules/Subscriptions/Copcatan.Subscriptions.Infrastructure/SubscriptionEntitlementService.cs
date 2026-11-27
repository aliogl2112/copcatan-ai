using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Subscriptions.Infrastructure;

/// <summary>Premium yetkisi: deneme, aktif, grace period veya süresi bitmemiş iptal (<see cref="Subscription.GrantsEntitlement"/>).</summary>
internal sealed class SubscriptionEntitlementService(SubscriptionsDbContext db, TimeProvider time) : IEntitlementService
{
    public Task<bool> HasPremiumAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.Subscriptions.AsNoTracking().AnyAsync(
            s => s.UserId == userId && s.ExpiresAt > now
                && (s.State == SubscriptionState.InTrial || s.State == SubscriptionState.Active
                    || s.State == SubscriptionState.InGracePeriod || s.State == SubscriptionState.Canceled),
            cancellationToken);
    }
}
