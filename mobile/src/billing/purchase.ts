import {
  isBillingAvailable,
  purchaseAsync,
  queryActivePurchasesAsync,
  type NativePurchase,
} from '../../modules/billing';
import { ApiError, NetworkError } from '../api/http';
import { restorePurchases, verifyPurchase, type SubscriptionStatus } from './billingApi';
import type { Plan } from './plans';

export type PurchaseOutcome =
  'entitled' | 'pending' | 'canceled' | 'unavailable' | 'network' | 'failed';

export type RestoreOutcome = 'restored' | 'nothing' | 'unavailable' | 'network' | 'failed';

function ownTokens(purchases: readonly NativePurchase[], productId: string): string[] {
  return purchases
    .filter((p) => p.state === 'purchased' && p.products.includes(productId))
    .map((p) => p.purchaseToken);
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

/**
 * Play satın alma akışı → token sunucuda doğrulanır (acknowledge sunucuda). Plan değişikliğinde mevcut token
 * `oldPurchaseToken` olarak verilir; sunucu eski kaydı `linkedPurchaseToken` ile kapatır.
 */
export async function purchasePlan(
  plan: Plan,
  status: SubscriptionStatus,
): Promise<PurchaseOutcome> {
  if (!isBillingAvailable()) return 'unavailable';
  try {
    const old = status.entitled
      ? (ownTokens(await queryActivePurchasesAsync(), status.productId)[0] ?? null)
      : null;
    const result = await purchaseAsync(
      status.productId,
      plan.offerToken,
      status.obfuscatedAccountId,
      old,
    );
    switch (result.status) {
      case 'canceled':
        return 'canceled';
      case 'alreadyOwned':
        return (await restoreAll(status.productId)) === 'restored' ? 'entitled' : 'failed';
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
    let entitled = false;
    for (const token of ownTokens(result.purchases, status.productId)) {
      entitled = (await verifyPurchase(token)).entitled || entitled;
    }
    return entitled ? 'entitled' : 'failed';
  } catch (error) {
    return outcomeOf(error);
  }
}

/** "Satın alımları geri yükle": cihazdaki Play aboneliklerini sunucuya doğrulatır. */
export async function restoreAll(productId: string): Promise<RestoreOutcome> {
  if (!isBillingAvailable()) return 'unavailable';
  try {
    const tokens = ownTokens(await queryActivePurchasesAsync(), productId);
    if (tokens.length === 0) return 'nothing';
    return (await restorePurchases(tokens)).entitled ? 'restored' : 'nothing';
  } catch (error) {
    const outcome = outcomeOf(error);
    return outcome === 'pending' ? 'nothing' : outcome;
  }
}

/**
 * Açılışta ve akış dışı güncellemede: onaylanmamış satın alımlar sunucuya doğrulatılır (ödeme sonrası ağ koptuysa
 * Play 3 gün içinde onay bekler). Sessizdir; hata bir sonraki açılışta yeniden denenir.
 */
export async function verifyUnacknowledged(
  purchases: readonly NativePurchase[],
  productId: string,
): Promise<boolean> {
  let changed = false;
  for (const purchase of purchases) {
    if (
      purchase.state !== 'purchased' ||
      purchase.acknowledged ||
      !purchase.products.includes(productId)
    )
      continue;
    try {
      await verifyPurchase(purchase.purchaseToken);
      changed = true;
    } catch {
      // Sonraki açılışta tekrar denenir; sunucu tarafı onay işi de 3 gün boyunca dener.
    }
  }
  return changed;
}

export async function syncUnacknowledged(productId: string): Promise<boolean> {
  if (!isBillingAvailable()) return false;
  try {
    return await verifyUnacknowledged(await queryActivePurchasesAsync(), productId);
  } catch {
    return false;
  }
}
