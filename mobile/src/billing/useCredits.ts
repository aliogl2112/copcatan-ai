import { useQuery } from '@tanstack/react-query';

import { creditsQueryKey, fetchCredits } from './billingApi';

/** Mesaj hakkı bakiyesi sunucudan (defter sunucuda); istemci yalnızca gösterir. */
export function useCredits() {
  return useQuery({ queryKey: creditsQueryKey, queryFn: fetchCredits, staleTime: 15_000 });
}
