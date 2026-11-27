import { act, fireEvent, screen, waitFor } from '@testing-library/react-native';
import { router } from 'expo-router';
import { Linking } from 'react-native';

import * as billingNative from '../modules/billing';
import type { PricingPhase, SubscriptionOffer } from '../modules/billing';
import { ApiError } from '../src/api/http';
import PaywallScreen from '../src/app/paywall';
import {
  fetchSubscriptionStatus,
  restorePurchases,
  verifyPurchase,
  type SubscriptionStatus,
} from '../src/billing/billingApi';
import { buildPlans, manageSubscriptionUrl, parsePeriod } from '../src/billing/plans';
import { purchasePlan, restoreAll, verifyUnacknowledged } from '../src/billing/purchase';
import { SubscriptionCard } from '../src/billing/SubscriptionCard';
import { changeLanguage } from '../src/i18n';
import { kv, prefKeys } from '../src/storage/kv';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
}));

jest.mock('../src/billing/billingApi', () => ({
  subscriptionQueryKey: ['subscription'],
  fetchSubscriptionStatus: jest.fn(),
  verifyPurchase: jest.fn(),
  restorePurchases: jest.fn(),
}));

type BillingMock = typeof billingNative & {
  __billing: {
    state: {
      offers: unknown[];
      purchaseResult: { status: string; purchases: unknown[] };
      active: unknown[];
    };
  };
};
const native = billingNative as BillingMock;

// Tutarlar yalnızca testte "Play'den gelen" veri olarak durur; uygulama kodunda fiyat yoktur.
const phase = (
  micros: number,
  formatted: string,
  period: string,
  recurrenceMode = 1,
): PricingPhase => ({
  formattedPrice: formatted,
  priceAmountMicros: micros,
  priceCurrencyCode: 'TRY',
  billingPeriod: period,
  billingCycleCount: recurrenceMode === 1 ? 0 : 1,
  recurrenceMode,
});

const OFFERS: SubscriptionOffer[] = [
  {
    basePlanId: 'weekly',
    offerId: null,
    offerToken: 'tok-weekly',
    pricingPhases: [phase(100_000_000, '₺100,00', 'P1W')],
  },
  {
    basePlanId: 'weekly',
    offerId: 'trial-7d',
    offerToken: 'tok-weekly-trial',
    pricingPhases: [phase(0, 'Ücretsiz', 'P1W', 2), phase(100_000_000, '₺100,00', 'P1W')],
  },
  {
    basePlanId: 'monthly',
    offerId: null,
    offerToken: 'tok-monthly',
    pricingPhases: [phase(300_000_000, '₺300,00', 'P1M')],
  },
  {
    basePlanId: 'yearly',
    offerId: null,
    offerToken: 'tok-yearly',
    pricingPhases: [phase(2_600_000_000, '₺2.600,00', 'P1Y')],
  },
  {
    basePlanId: 'daily',
    offerId: null,
    offerToken: 'tok-daily',
    pricingPhases: [phase(10_000_000, '₺10,00', 'P1D')],
  },
];

const status = (over: Partial<SubscriptionStatus> = {}): SubscriptionStatus => ({
  status: 'none',
  entitled: false,
  plan: null,
  expiresAt: null,
  autoRenewing: false,
  quota: null,
  productId: 'cop_premium',
  packageName: 'ai.copcatan.app',
  obfuscatedAccountId: 'a'.repeat(64),
  ...over,
});

const purchased = (token: string, acknowledged = false) => ({
  purchaseToken: token,
  products: ['cop_premium'],
  state: 'purchased' as const,
  acknowledged,
  autoRenewing: true,
});

beforeEach(async () => {
  jest.clearAllMocks();
  native.__billing.state.offers = OFFERS;
  native.__billing.state.purchaseResult = { status: 'ok', purchases: [] };
  native.__billing.state.active = [];
  kv.remove(prefKeys.themePreference);
  await act(() => changeLanguage('tr'));
});

describe("plan kartları (§7: fiyat ProductDetails'ten, rozet dinamik)", () => {
  it('ISO süre ayrıştırılır', () => {
    expect(parsePeriod('P1W')).toEqual({ unit: 'week', count: 1 });
    expect(parsePeriod('P7D')).toEqual({ unit: 'day', count: 7 });
    expect(parsePeriod('P1Y')).toEqual({ unit: 'year', count: 1 });
    expect(parsePeriod('P1Y2M')).toBeNull();
  });

  it("deneme offer'ı seçilir, tasarruf ve en avantajlı fiyatlardan hesaplanır, bilinmeyen plan atlanır", () => {
    const plans = buildPlans(OFFERS);

    expect(plans.map((p) => p.id)).toEqual(['weekly', 'monthly', 'yearly']);
    expect(plans[0]).toMatchObject({
      offerToken: 'tok-weekly-trial',
      trialDays: 7,
      savingsPercent: 0,
      bestValue: false,
    });
    expect(plans[0]?.price.formattedPrice).toBe('₺100,00');
    // Aylık: 300 / (52/12) ≈ 69,2/hafta → %31; yıllık: 2600/52 = 50/hafta → %50.
    expect(plans[1]).toMatchObject({ savingsPercent: 31, bestValue: false, trialDays: null });
    expect(plans[2]).toMatchObject({ savingsPercent: 50, bestValue: true });
  });

  it('fiyat değişince rozet ve yüzde değişir (koda gömülü değil)', () => {
    const cheapWeekly = OFFERS.map((o) =>
      o.basePlanId === 'weekly'
        ? {
            ...o,
            pricingPhases: o.pricingPhases.map((p) =>
              p.priceAmountMicros ? { ...p, priceAmountMicros: 40_000_000 } : p,
            ),
          }
        : o,
    );
    const plans = buildPlans(cheapWeekly);
    expect(plans.find((p) => p.bestValue)?.id).toBe('weekly');
  });

  it('farklı para biriminde karşılaştırma yapılmaz', () => {
    const mixed = OFFERS.map((o) =>
      o.basePlanId === 'yearly'
        ? { ...o, pricingPhases: o.pricingPhases.map((p) => ({ ...p, priceCurrencyCode: 'USD' })) }
        : o,
    );
    expect(buildPlans(mixed).every((p) => !p.bestValue && p.savingsPercent === 0)).toBe(true);
  });

  it('aboneliği yönet derin bağlantısı', () => {
    expect(manageSubscriptionUrl('cop_premium', 'ai.copcatan.app')).toBe(
      'https://play.google.com/store/account/subscriptions?sku=cop_premium&package=ai.copcatan.app',
    );
    expect(manageSubscriptionUrl()).toBe('https://play.google.com/store/account/subscriptions');
  });
});

describe('satın alma akışı (token sunucuda doğrulanır)', () => {
  const plan = () => buildPlans(OFFERS)[2]!;

  it("başarılı satın alma sunucuya doğrulatılır, hesap kimliği Play'e verilir", async () => {
    native.__billing.state.purchaseResult = { status: 'ok', purchases: [purchased('t-new')] };
    jest.mocked(verifyPurchase).mockResolvedValue(status({ status: 'active', entitled: true }));

    await expect(purchasePlan(plan(), status())).resolves.toBe('entitled');

    expect(native.purchaseAsync).toHaveBeenCalledWith(
      'cop_premium',
      'tok-yearly',
      'a'.repeat(64),
      null,
    );
    expect(verifyPurchase).toHaveBeenCalledWith('t-new');
  });

  it('plan değişikliğinde mevcut token eski token olarak gider', async () => {
    native.__billing.state.active = [purchased('t-old', true)];
    native.__billing.state.purchaseResult = { status: 'ok', purchases: [purchased('t-new')] };
    jest.mocked(verifyPurchase).mockResolvedValue(status({ status: 'active', entitled: true }));

    await purchasePlan(plan(), status({ status: 'active', entitled: true, plan: 'weekly' }));

    expect(native.purchaseAsync).toHaveBeenCalledWith(
      'cop_premium',
      'tok-yearly',
      'a'.repeat(64),
      't-old',
    );
  });

  it('iptal, bekleyen ödeme ve sunucu bekliyor yanıtı', async () => {
    native.__billing.state.purchaseResult = { status: 'canceled', purchases: [] };
    await expect(purchasePlan(plan(), status())).resolves.toBe('canceled');

    native.__billing.state.purchaseResult = {
      status: 'ok',
      purchases: [{ ...purchased('t-p'), state: 'pending' }],
    };
    await expect(purchasePlan(plan(), status())).resolves.toBe('pending');

    native.__billing.state.purchaseResult = { status: 'ok', purchases: [purchased('t-q')] };
    jest.mocked(verifyPurchase).mockRejectedValue(new ApiError(409, 'purchase_pending'));
    await expect(purchasePlan(plan(), status())).resolves.toBe('pending');
    expect(verifyPurchase).toHaveBeenCalledTimes(1);
  });

  it('zaten sahip olunan abonelik geri yüklenir', async () => {
    native.__billing.state.purchaseResult = { status: 'alreadyOwned', purchases: [] };
    native.__billing.state.active = [purchased('t-owned', true)];
    jest.mocked(restorePurchases).mockResolvedValue(status({ status: 'active', entitled: true }));

    await expect(purchasePlan(plan(), status())).resolves.toBe('entitled');
    expect(restorePurchases).toHaveBeenCalledWith(['t-owned']);
  });

  it('geri yükleme: abonelik yoksa sunucuya gidilmez; Play yoksa unavailable', async () => {
    await expect(restoreAll('cop_premium')).resolves.toBe('nothing');
    expect(restorePurchases).not.toHaveBeenCalled();

    jest.mocked(native.isBillingAvailable).mockReturnValueOnce(false);
    await expect(restoreAll('cop_premium')).resolves.toBe('unavailable');
  });

  it('yalnızca onaylanmamış satın alımlar açılışta doğrulatılır', async () => {
    jest.mocked(verifyPurchase).mockResolvedValue(status({ entitled: true }));

    const changed = await verifyUnacknowledged(
      [
        purchased('t-ack', true),
        purchased('t-unack'),
        { ...purchased('t-x'), products: ['other'] },
      ],
      'cop_premium',
    );

    expect(changed).toBe(true);
    expect(verifyPurchase).toHaveBeenCalledTimes(1);
    expect(verifyPurchase).toHaveBeenCalledWith('t-unack');
  });
});

describe('paywall ekranı (§7 Play politikası, §10 skeleton)', () => {
  it('planlar gelene kadar skeleton, sonra Play fiyatları ve açık deneme/yenileme/iptal metni', async () => {
    let resolveStatus: (s: SubscriptionStatus) => void = () => undefined;
    jest.mocked(fetchSubscriptionStatus).mockReturnValue(new Promise((r) => (resolveStatus = r)));

    await renderWithProviders(<PaywallScreen />);
    expect(screen.getByTestId('paywall-skeleton')).toBeTruthy();
    expect(screen.queryByTestId('paywall-plan-weekly')).toBeNull();

    await act(async () => resolveStatus(status()));
    await waitFor(() => expect(screen.getByTestId('paywall-plan-yearly')).toBeTruthy());

    expect(screen.getByTestId('paywall-price-weekly').props.children).toBe(
      '7 gün ücretsiz, sonra ₺100,00 / hafta',
    );
    expect(screen.getByTestId('paywall-price-yearly').props.children).toBe('₺2.600,00 / yıl');
    expect(screen.getByTestId('paywall-best-yearly')).toBeTruthy();
    expect(screen.getByText('%50 tasarruf')).toBeTruthy();

    // Varsayılan seçim en avantajlı (deneme yok) → otomatik yenileme metni.
    expect(screen.getByTestId('paywall-disclosure').props.children).toContain(
      '₺2.600,00 / yıl olarak her dönem otomatik yenilenir',
    );
    expect(screen.getByTestId('paywall-cancel-path').props.children).toContain('iptal edebilirsin');

    await fireEvent.press(screen.getByTestId('paywall-plan-weekly'));
    const disclosure = String(screen.getByTestId('paywall-disclosure').props.children);
    expect(disclosure).toContain('Deneme 7 gün sürer');
    expect(disclosure).toContain('₺100,00 / hafta olarak otomatik yenilenir');
    expect(disclosure).toContain('Deneme bitmeden iptal edersen ücret alınmaz');
    expect(screen.getByText('Ücretsiz denemeyi başlat')).toBeTruthy();
    expect(screen.getByText('7 gün ücretsiz dene')).toBeTruthy();
  });

  it('satın alma doğrulanınca geri döner; geri yüklemede sonuç mesajı', async () => {
    jest.mocked(fetchSubscriptionStatus).mockResolvedValue(status());
    native.__billing.state.purchaseResult = { status: 'ok', purchases: [purchased('t-buy')] };
    jest.mocked(verifyPurchase).mockResolvedValue(status({ status: 'trial', entitled: true }));

    await renderWithProviders(<PaywallScreen />);
    await waitFor(() => expect(screen.getByTestId('paywall-plan-weekly')).toBeTruthy());
    await fireEvent.press(screen.getByTestId('paywall-restore'));
    await waitFor(() =>
      expect(screen.getByTestId('paywall-message').props.children).toBe(
        'Bu Google hesabında etkin abonelik bulunamadı.',
      ),
    );

    await fireEvent.press(screen.getByTestId('paywall-plan-weekly'));
    await fireEvent.press(screen.getByTestId('paywall-purchase'));
    await waitFor(() => expect(router.back).toHaveBeenCalled());
    expect(native.purchaseAsync).toHaveBeenCalledWith(
      'cop_premium',
      'tok-weekly-trial',
      'a'.repeat(64),
      null,
    );
  });

  it('Play planı dönmezse hata görünümü ve "aboneliği yönet" bağlantısı', async () => {
    jest.mocked(fetchSubscriptionStatus).mockResolvedValue(status());
    const openURL = jest.spyOn(Linking, 'openURL').mockResolvedValue(undefined);
    native.__billing.state.offers = [];

    await renderWithProviders(<PaywallScreen />);
    await waitFor(() => expect(screen.getByTestId('error-view')).toBeTruthy());
    expect(screen.getByText('Google Play ödemeleri bu cihazda kullanılamıyor.')).toBeTruthy();

    native.__billing.state.offers = OFFERS;
    await fireEvent.press(screen.getByText('Tekrar dene'));
    await waitFor(() => expect(screen.getByTestId('paywall-manage')).toBeTruthy());
    await fireEvent.press(screen.getByTestId('paywall-manage'));
    expect(openURL).toHaveBeenCalledWith(
      'https://play.google.com/store/account/subscriptions?sku=cop_premium&package=ai.copcatan.app',
    );
  });

  it('koyu temada ve İngilizce çalışır', async () => {
    kv.setString(prefKeys.themePreference, 'dark');
    await act(() => changeLanguage('en'));
    jest.mocked(fetchSubscriptionStatus).mockResolvedValue(status());

    await renderWithProviders(<PaywallScreen />);
    await waitFor(() => expect(screen.getByTestId('paywall-plan-weekly')).toBeTruthy());

    expect(screen.getByTestId('paywall-price-weekly').props.children).toBe(
      '7 days free, then ₺100,00 / week',
    );
    expect(screen.getByText('Best value')).toBeTruthy();
  });
});

describe('abonelik kartı (ana ekran durumu)', () => {
  it('deneme, kalan analiz', async () => {
    jest.mocked(fetchSubscriptionStatus).mockResolvedValue(
      status({
        status: 'trial',
        entitled: true,
        plan: 'weekly',
        expiresAt: '2026-12-04T10:00:00Z',
        quota: { limit: 15, remaining: 12, periodEndsAt: '2026-12-04T10:00:00Z', isTrial: true },
      }),
    );
    await renderWithProviders(<SubscriptionCard />);

    await waitFor(() =>
      expect(screen.getByTestId('subscription-status').props.children).toBe(
        'Ücretsiz deneme: 4 Aralık 2026 tarihine kadar',
      ),
    );
    expect(screen.getByTestId('subscription-quota').props.children).toBe(
      'Deneme boyunca kalan analiz: 12 / 15',
    );
    expect(screen.queryByTestId('subscription-subscribe')).toBeNull();
  });

  it('grace uyarı tonunda; abonelik yoksa planlara gider', async () => {
    jest
      .mocked(fetchSubscriptionStatus)
      .mockResolvedValueOnce(
        status({ status: 'grace', entitled: true, expiresAt: '2026-12-04T10:00:00Z' }),
      );
    const first = await renderWithProviders(<SubscriptionCard />);
    await waitFor(() =>
      expect(String(screen.getByTestId('subscription-status').props.children)).toContain(
        'Ödeme alınamadı',
      ),
    );
    first.unmount();

    jest.mocked(fetchSubscriptionStatus).mockResolvedValueOnce(status({ status: 'expired' }));
    await renderWithProviders(<SubscriptionCard />);
    await waitFor(() =>
      expect(screen.getByTestId('subscription-status').props.children).toBe(
        'Aboneliğin sona erdi.',
      ),
    );
    await fireEvent.press(screen.getByTestId('subscription-subscribe'));
    expect(router.push).toHaveBeenCalledWith('/paywall');
  });
});
