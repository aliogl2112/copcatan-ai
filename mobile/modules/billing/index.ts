import { requireOptionalNativeModule } from 'expo';

/**
 * Google Play Billing yerel modülü (ADR-036, Billing Library 9.1.0). Fiyatlar `ProductDetails`'ten gelir;
 * acknowledge sunucuda yapılır. Satın alma token'ı yalnızca sunucuya gönderilir, loglanmaz, saklanmaz.
 */
export type PricingPhase = {
  formattedPrice: string;
  priceAmountMicros: number;
  priceCurrencyCode: string;
  /** ISO 8601 süre (ör. `P1W`, `P1M`, `P1Y`, `P7D`). */
  billingPeriod: string;
  billingCycleCount: number;
  /** 1 sınırsız yenilenen, 2 sınırlı, 3 yenilenmeyen (Play `RecurrenceMode`). */
  recurrenceMode: number;
};

export type SubscriptionOffer = {
  basePlanId: string;
  offerId: string | null;
  offerToken: string;
  pricingPhases: PricingPhase[];
};

export type NativePurchase = {
  purchaseToken: string;
  products: string[];
  state: 'purchased' | 'pending' | 'unknown';
  acknowledged: boolean;
  autoRenewing: boolean;
};

export type PurchaseStatus =
  'ok' | 'canceled' | 'alreadyOwned' | 'network' | 'unavailable' | 'error';

export type PurchaseResult = { status: PurchaseStatus; purchases: NativePurchase[] };

type Subscription = { remove(): void };

type BillingNative = {
  getPlansAsync(productId: string): Promise<SubscriptionOffer[]>;
  purchaseAsync(
    productId: string,
    offerToken: string,
    obfuscatedAccountId: string,
    oldPurchaseToken: string | null,
  ): Promise<PurchaseResult>;
  queryActivePurchasesAsync(): Promise<NativePurchase[]>;
  addListener(
    event: 'onPurchasesUpdated',
    listener: (result: PurchaseResult) => void,
  ): Subscription;
};

const native = requireOptionalNativeModule<BillingNative>('CopcatanBilling');

/** Native hata kodları (Kotlin `CodedException`). */
export const BillingErrors = {
  unavailable: 'ERR_BILLING_UNAVAILABLE',
  productNotFound: 'ERR_BILLING_PRODUCT_NOT_FOUND',
  busy: 'ERR_BILLING_BUSY',
  network: 'ERR_BILLING_NETWORK',
  failed: 'ERR_BILLING_FAILED',
} as const;

function unavailable(): Error {
  return Object.assign(new Error('Billing native modülü yok'), { code: BillingErrors.unavailable });
}

export function isBillingAvailable(): boolean {
  return native !== null;
}

export async function getPlansAsync(productId: string): Promise<SubscriptionOffer[]> {
  if (!native) throw unavailable();
  return native.getPlansAsync(productId);
}

export async function purchaseAsync(
  productId: string,
  offerToken: string,
  obfuscatedAccountId: string,
  oldPurchaseToken: string | null = null,
): Promise<PurchaseResult> {
  if (!native) throw unavailable();
  return native.purchaseAsync(productId, offerToken, obfuscatedAccountId, oldPurchaseToken);
}

export async function queryActivePurchasesAsync(): Promise<NativePurchase[]> {
  if (!native) throw unavailable();
  return native.queryActivePurchasesAsync();
}

/** Akış dışı satın alma güncellemeleri (ör. bekleyen ödeme tamamlandı). */
export function addPurchasesUpdatedListener(
  listener: (result: PurchaseResult) => void,
): Subscription {
  return native?.addListener('onPurchasesUpdated', listener) ?? { remove: () => undefined };
}
