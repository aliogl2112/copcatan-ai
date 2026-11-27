import {
  isBillingAvailable,
  purchaseAsync,
  queryUnconsumedPurchasesAsync,
  type NativePurchase,
} from '../../modules/billing';
import { ApiError, NetworkError } from '../api/http';
import { restorePurchases, verifyPurchase, type CreditStatus } from './billingApi';

export type PurchaseOutcome =
  'credited' | 'pending' | 'canceled' | 'unavailable' | 'network' | 'failed';

export type RestoreOutcome = 'restored' | 'nothing' | 'unavailable' | 'network' | 'failed';

function completed(
  purchases: readonly NativePurchase[],
): { productId: string; purchaseToken: string }[] {
  return purchases
    .filter((p) => p.state === 'purchased' && p.products.length > 0)
    .map((p) => ({ productId: p.products[0]!, purchaseToken: p.purchaseToken }));
}

function outcomeOf(error: unknown): 'pending' | 'unavailable' | 'network' | 'failed' {
  if (error instanceof NetworkError) return 'network';
  if (error instanceof ApiError) {
    if (error.code === 'purchase_pending') return 'pending';
    if (error.code === 'billing_unavailable') return 'network';
  }
  const code = (error as { code?: unknown } | null)?.code;
  if (code === 'ERR_BILLING_UNAVAILABLE') return 'unavailable';
  if (code === 'ERR_BILLING_NETWORK') return 'network';
  return 'failed';
}

/** Play satın alma akışı → token sunucuda doğrulanır, hak deftere yazılır ve consume edilir (ADR-038). */
export async function buyPackage(
  productId: string,
  status: CreditStatus,
): Promise<PurchaseOutcome> {
  if (!isBillingAvailable()) return 'unavailable';
  try {
    const result = await purchaseAsync(productId, status.obfuscatedAccountId);
    switch (result.status) {
      case 'canceled':
        return 'canceled';
      case 'alreadyOwned':
        // Önceki satın alım sunucuda tamamlanmamış: önce onu kredile, kullanıcı yeniden alabilir.
        return (await restoreUnconsumed()) === 'restored' ? 'credited' : 'failed';
      case 'network':
        return 'network';
      case 'unavailable':
        return 'unavailable';
      case 'error':
        return 'failed';
      case 'ok':
        break;
    }
    if (result.purchases.some((p) => p.state === 'pending')) return 'pending';
    const done = completed(result.purchases);
    for (const p of done) {
      await verifyPurchase(p.productId, p.purchaseToken);
    }
    return done.length > 0 ? 'credited' : 'failed';
  } catch (error) {
    return outcomeOf(error);
  }
}

/** "Satın alımları geri yükle": bakiye sunucuda; burada yalnızca yarım kalmış (consume edilmemiş) satın alımlar tamamlanır. */
export async function restoreUnconsumed(): Promise<RestoreOutcome> {
  if (!isBillingAvailable()) return 'unavailable';
  try {
    const done = completed(await queryUnconsumedPurchasesAsync());
    if (done.length === 0) return 'nothing';
    await restorePurchases(done);
    return 'restored';
  } catch (error) {
    const outcome = outcomeOf(error);
    return outcome === 'pending' ? 'nothing' : outcome;
  }
}

/** Açılışta ve akış dışı güncellemede sessiz tamamlama; hata bir sonraki açılışta yeniden denenir. */
export async function completePurchases(purchases?: readonly NativePurchase[]): Promise<boolean> {
  if (!isBillingAvailable()) return false;
  try {
    const done = completed(purchases ?? (await queryUnconsumedPurchasesAsync()));
    if (done.length === 0) return false;
    await restorePurchases(done);
    return true;
  } catch {
    return false;
  }
}
