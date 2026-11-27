import type { PricingPhase, SubscriptionOffer } from '../../modules/billing';

/** Paywall'da gösterilen base planlar ve sırası (§7). Fiyat burada yok; yalnızca `ProductDetails`'ten okunur. */
export const PLAN_ORDER = ['weekly', 'monthly', 'yearly'] as const;
export type PlanId = (typeof PLAN_ORDER)[number];

export type PeriodUnit = 'day' | 'week' | 'month' | 'year';
export type Period = { unit: PeriodUnit; count: number };

export type Plan = {
  id: PlanId;
  offerToken: string;
  /** Yenilenen fiyat fazı (deneme sonrası ödenecek tutar). */
  price: PricingPhase;
  period: Period;
  /** Ücretsiz deneme günü; Play yalnızca uygun (yeni) müşteriye deneme offer'ı döndürür. */
  trialDays: number | null;
  /** Haftalık plana göre tasarruf yüzdesi (dinamik, fiyatlardan). */
  savingsPercent: number;
  bestValue: boolean;
};

const WEEKS_PER: Record<PeriodUnit, number> = { day: 1 / 7, week: 1, month: 52 / 12, year: 52 };

/** ISO 8601 süre: yalnızca Play'in kullandığı tek birimli biçim (`P1W`, `P3M`, `P1Y`, `P7D`). */
export function parsePeriod(iso: string): Period | null {
  const match = /^P(\d{1,3})([DWMY])$/.exec(iso);
  if (!match) return null;
  const units: Record<string, PeriodUnit> = { D: 'day', W: 'week', M: 'month', Y: 'year' };
  const unit = units[match[2] ?? ''];
  return unit ? { unit, count: Number(match[1]) } : null;
}

function periodDays(period: Period): number {
  return Math.round(period.count * WEEKS_PER[period.unit] * 7);
}

function isPlanId(value: string): value is PlanId {
  return PLAN_ORDER.some((id) => id === value);
}

function trialDaysOf(offer: SubscriptionOffer): number | null {
  const free = offer.pricingPhases.find((p) => p.priceAmountMicros === 0);
  const period = free ? parsePeriod(free.billingPeriod) : null;
  return period ? periodDays(period) * Math.max(1, free?.billingCycleCount ?? 1) : null;
}

/**
 * Offer'lardan plan kartları: base plan başına deneme offer'ı varsa o (uygunluk Play'de), yoksa base offer.
 * En avantajlı rozeti ve tasarruf yüzdesi haftalık eşdeğer fiyattan hesaplanır; hiçbir tutar koda gömülmez.
 */
export function buildPlans(offers: readonly SubscriptionOffer[]): Plan[] {
  const plans: Plan[] = [];
  for (const id of PLAN_ORDER) {
    const candidates = offers.filter((o) => o.basePlanId === id && isPlanId(o.basePlanId));
    const offer =
      candidates.find((o) => trialDaysOf(o) !== null) ??
      candidates.find((o) => o.offerId === null) ??
      candidates[0];
    const price =
      offer?.pricingPhases.find((p) => p.recurrenceMode === 1) ?? offer?.pricingPhases.at(-1);
    const period = price ? parsePeriod(price.billingPeriod) : null;
    if (!offer || !price || !period || price.priceAmountMicros <= 0) continue;
    plans.push({
      id,
      offerToken: offer.offerToken,
      price,
      period,
      trialDays: trialDaysOf(offer),
      savingsPercent: 0,
      bestValue: false,
    });
  }

  const weekly = (p: Plan) =>
    p.price.priceAmountMicros / (p.period.count * WEEKS_PER[p.period.unit]);
  const sameCurrency = plans.every(
    (p) => p.price.priceCurrencyCode === plans[0]?.price.priceCurrencyCode,
  );
  if (plans.length < 2 || !sameCurrency) return plans;

  const highest = Math.max(...plans.map(weekly));
  const lowest = Math.min(...plans.map(weekly));
  return plans.map((p) => {
    const savingsPercent = Math.max(0, Math.round((1 - weekly(p) / highest) * 100));
    return { ...p, savingsPercent, bestValue: savingsPercent > 0 && weekly(p) === lowest };
  });
}

/** Play'de abonelik yönetimi derin bağlantısı (iptal, ödeme yöntemi, plan değişikliği). */
export function manageSubscriptionUrl(productId?: string, packageName?: string): string {
  const base = 'https://play.google.com/store/account/subscriptions';
  return productId && packageName
    ? `${base}?sku=${encodeURIComponent(productId)}&package=${encodeURIComponent(packageName)}`
    : base;
}
