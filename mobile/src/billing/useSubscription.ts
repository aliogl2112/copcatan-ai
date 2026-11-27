import { useQuery } from '@tanstack/react-query';

import { fetchSubscriptionStatus, subscriptionQueryKey } from './billingApi';

/** Abonelik durumu sunucudan (yetki sunucuda hesaplanır); istemci yalnızca gösterir. */
export function useSubscription() {
  return useQuery({
    queryKey: subscriptionQueryKey,
    queryFn: fetchSubscriptionStatus,
    staleTime: 30_000,
  });
}
