import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';

import { addCreditsRequestListener, setOverlayCreditBalance } from '../../modules/overlay';
import { creditsQueryKey, fetchCredits, type CreditStatus } from '../billing/billingApi';

/** Overlay panelinde gösterilecek değer: sınırsız geliştirme modunda veya bilinmiyorsa gösterilmez. */
export function overlayCreditValue(status: CreditStatus | undefined): number | null {
  if (!status || status.unlimited) return null;
  return status.balance;
}

/**
 * Seçenek panelindeki "Kalan hak" (§2.3): bakiye sunucudan okunur ve native belleğe yalnızca gösterim için iter;
 * harcama kararı her zaman sunucudadır (§7). Overlay panel açılınca veya üretimden sonra yenileme ister.
 */
export function useOverlayCreditsBridge(signedIn: boolean) {
  const queryClient = useQueryClient();
  const { data } = useQuery({
    queryKey: creditsQueryKey,
    queryFn: fetchCredits,
    staleTime: 15_000,
    enabled: signedIn,
  });

  useEffect(() => {
    setOverlayCreditBalance(signedIn ? overlayCreditValue(data) : null);
  }, [signedIn, data]);

  useEffect(() => {
    if (!signedIn) return undefined;
    const subscription = addCreditsRequestListener(() => {
      void queryClient.invalidateQueries({ queryKey: creditsQueryKey });
    });
    return () => subscription?.remove();
  }, [signedIn, queryClient]);
}
