import { requireOptionalNativeModule } from 'expo';

/**
 * Google Play Billing yerel modülü (ADR-036, ADR-038; Billing Library 9.1.0), tüketilebilir mesaj hakkı paketleri.
 * Fiyatlar `ProductDetails`'ten gelir; doğrulama, kredilendirme ve consume sunucuda yapılır. Satın alma token'ı yalnızca
 * sunucuya gönderilir, loglanmaz, saklanmaz.
 */
export type StoreProduct = {
  productId: string;
  formattedPrice: string;
  priceAmountMicros: number;
  priceCurrencyCode: string;
};

export type NativePurchase = {
  purchaseToken: string;
  products: string[];
  state: 'purchased' | 'pending' | 'unknown';
  acknowledged: boolean;
};

export type PurchaseStatus =
  'ok' | 'canceled' | 'alreadyOwned' | 'network' | 'unavailable' | 'error';

export type PurchaseResult = { status: PurchaseStatus; purchases: NativePurchase[] };

type Subscription = { remove(): void };

type BillingNative = {
  getAndroidId(): string | null;
  getProductsAsync(productIds: string[]): Promise<StoreProduct[]>;
  purchaseAsync(productId: string, obfuscatedAccountId: string): Promise<PurchaseResult>;
  queryUnconsumedPurchasesAsync(): Promise<NativePurchase[]>;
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

/**
 * Uygulamaya özgü Android ID (reklam kimliği değil). Yalnızca dolandırıcılık önleme için girişte sunucuya gider; sunucu
 * yalnızca blind index tutar (ADR-038). Modül yoksa `null`.
 */
export function getAndroidId(): string | null {
  return native?.getAndroidId() ?? null;
}

export async function getProductsAsync(productIds: string[]): Promise<StoreProduct[]> {
  if (!native) throw unavailable();
  return native.getProductsAsync(productIds);
}

export async function purchaseAsync(
  productId: string,
  obfuscatedAccountId: string,
): Promise<PurchaseResult> {
  if (!native) throw unavailable();
  return native.purchaseAsync(productId, obfuscatedAccountId);
}

export async function queryUnconsumedPurchasesAsync(): Promise<NativePurchase[]> {
  if (!native) throw unavailable();
  return native.queryUnconsumedPurchasesAsync();
}

/** Akış dışı satın alma güncellemeleri (ör. bekleyen ödeme tamamlandı). */
export function addPurchasesUpdatedListener(
  listener: (result: PurchaseResult) => void,
): Subscription {
  return native?.addListener('onPurchasesUpdated', listener) ?? { remove: () => undefined };
}
