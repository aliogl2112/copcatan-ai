import type { StoreProduct } from '../../modules/billing';
import type { CreditPackage } from './billingApi';

/** Mağaza kartı: hak sayısı sunucudan, fiyat Play `ProductDetails`'ten (koda gömülü değil). */
export type PackageCard = {
  productId: string;
  credits: number;
  price: StoreProduct;
  /** Hak başı fiyat (mikro birim); rozet ve tasarruf buradan hesaplanır. */
  microsPerCredit: number;
  /** En küçük pakete göre hak başı tasarruf yüzdesi. */
  savingsPercent: number;
  bestValue: boolean;
};

/** Sunucunun bildirdiği paketlerle Play fiyatlarını eşler; Play'de bulunmayan paket gösterilmez. */
export function buildPackages(
  packages: readonly CreditPackage[],
  products: readonly StoreProduct[],
): PackageCard[] {
  const cards = packages
    .map((p) => {
      const price = products.find((x) => x.productId === p.productId);
      return price && p.credits > 0 && price.priceAmountMicros > 0
        ? {
            productId: p.productId,
            credits: p.credits,
            price,
            microsPerCredit: price.priceAmountMicros / p.credits,
          }
        : null;
    })
    .filter((c): c is Omit<PackageCard, 'savingsPercent' | 'bestValue'> => c !== null)
    .sort((a, b) => a.credits - b.credits);

  const sameCurrency = cards.every(
    (c) => c.price.priceCurrencyCode === cards[0]?.price.priceCurrencyCode,
  );
  if (cards.length < 2 || !sameCurrency) {
    return cards.map((c) => ({ ...c, savingsPercent: 0, bestValue: false }));
  }

  const base = cards[0]!.microsPerCredit;
  const lowest = Math.min(...cards.map((c) => c.microsPerCredit));
  return cards.map((c) => {
    const savingsPercent = Math.max(0, Math.round((1 - c.microsPerCredit / base) * 100));
    return { ...c, savingsPercent, bestValue: savingsPercent > 0 && c.microsPerCredit === lowest };
  });
}

/** Hak başı fiyat metni: Play'in para birimiyle, cihaz diline göre biçimlenir. */
export function formatPerCredit(card: PackageCard, language: string): string {
  return new Intl.NumberFormat(language === 'tr' ? 'tr-TR' : 'en-US', {
    style: 'currency',
    currency: card.price.priceCurrencyCode,
    maximumFractionDigits: 2,
  }).format(card.microsPerCredit / 1_000_000);
}
