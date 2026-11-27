import type { TFunction } from 'i18next';

import type { Plan, PlanId } from './plans';

/** Anahtarlar düz metin olarak geçer (eksik/fazla anahtar testi kaynağı tarar). */
const PLAN_NAME = {
  weekly: 'paywall.planWeekly',
  monthly: 'paywall.planMonthly',
  yearly: 'paywall.planYearly',
} as const satisfies Record<PlanId, string>;

export function planName(t: TFunction, id: string | null | undefined): string {
  return id && id in PLAN_NAME ? t(PLAN_NAME[id as PlanId]) : (id ?? '');
}

/** "199,99 ₺ / hafta": tutar Play'in biçimlendirdiği metin, dönem çeviri anahtarından. */
export function recurringPrice(t: TFunction, plan: Plan): string {
  const price = plan.price.formattedPrice;
  if (plan.period.count === 1 && plan.period.unit === 'week')
    return t('paywall.priceWeek', { price });
  if (plan.period.count === 1 && plan.period.unit === 'month')
    return t('paywall.priceMonth', { price });
  if (plan.period.count === 1 && plan.period.unit === 'year')
    return t('paywall.priceYear', { price });
  return price;
}
