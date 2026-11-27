import { act, fireEvent, screen, waitFor } from '@testing-library/react-native';

import * as billingNative from '../modules/billing';
import type { StoreProduct } from '../modules/billing';
import { ApiError } from '../src/api/http';
import StoreScreen from '../src/app/store';
import {
  fetchCredits,
  restorePurchases,
  verifyPurchase,
  type CreditStatus,
} from '../src/billing/billingApi';
import { buildPackages, formatPerCredit } from '../src/billing/packages';
import { buyPackage, completePurchases, restoreUnconsumed } from '../src/billing/purchase';
import { changeLanguage } from '../src/i18n';
import { kv, prefKeys } from '../src/storage/kv';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
}));

jest.mock('../src/billing/billingApi', () => ({
  creditsQueryKey: ['credits'],
  fetchCredits: jest.fn(),
  fetchLedger: jest.fn(),
  verifyPurchase: jest.fn(),
  restorePurchases: jest.fn(),
}));

type BillingMock = typeof billingNative & {
  __billing: {
    state: {
      products: unknown[];
      purchaseResult: { status: string; purchases: unknown[] };
      unconsumed: unknown[];
    };
  };
};
const native = billingNative as BillingMock;

// Tutarlar yalnızca testte "Play'den gelen" veri olarak durur; uygulama kodunda fiyat yoktur.
const product = (
  productId: string,
  micros: number,
  formatted: string,
  currency = 'TRY',
): StoreProduct => ({
  productId,
  formattedPrice: formatted,
  priceAmountMicros: micros,
  priceCurrencyCode: currency,
});

const PRODUCTS: StoreProduct[] = [
  product('credits_50', 100_000_000, '₺100,00'),
  product('credits_150', 240_000_000, '₺240,00'),
  product('credits_500', 650_000_000, '₺650,00'),
  product('credits_1000', 1_000_000_000, '₺1.000,00'),
];

const PACKAGES = [
  { productId: 'credits_50', credits: 50 },
  { productId: 'credits_150', credits: 150 },
  { productId: 'credits_500', credits: 500 },
  { productId: 'credits_1000', credits: 1000 },
];

const status = (over: Partial<CreditStatus> = {}): CreditStatus => ({
  balance: 10,
  unlimited: false,
  packages: PACKAGES,
  costs: { analyze: 1, refine: 1, freeRefinesPerAnalysis: 3, profileTiers: [] },
  packageName: 'ai.copcatan.app',
  obfuscatedAccountId: 'a'.repeat(64),
  ...over,
});

const purchased = (token: string, productId = 'credits_50') => ({
  purchaseToken: token,
  products: [productId],
  state: 'purchased' as const,
  acknowledged: false,
});

beforeEach(async () => {
  jest.clearAllMocks();
  jest.mocked(fetchCredits).mockReset();
  native.__billing.state.products = PRODUCTS;
  native.__billing.state.purchaseResult = { status: 'ok', purchases: [] };
  native.__billing.state.unconsumed = [];
  kv.remove(prefKeys.themePreference);
  await act(() => changeLanguage('tr'));
});

describe("paket kartları (§7: hak sunucudan, fiyat ProductDetails'ten)", () => {
  it('hak başı fiyat, tasarruf ve en avantajlı fiyatlardan hesaplanır', () => {
    const cards = buildPackages(PACKAGES, PRODUCTS);

    expect(cards.map((c) => c.productId)).toEqual([
      'credits_50',
      'credits_150',
      'credits_500',
      'credits_1000',
    ]);
    // 50: 2,00 / hak; 150: 1,60 (%20); 500: 1,30 (%35); 1000: 1,00 (%50).
    expect(cards.map((c) => c.savingsPercent)).toEqual([0, 20, 35, 50]);
    expect(cards.filter((c) => c.bestValue).map((c) => c.productId)).toEqual(['credits_1000']);
    expect(formatPerCredit(cards[0]!, 'tr')).toContain('2,00');
  });

  it("Play'de olmayan paket gösterilmez, farklı para biriminde karşılaştırma yapılmaz", () => {
    const missing = buildPackages(PACKAGES, PRODUCTS.slice(0, 2));
    expect(missing.map((c) => c.productId)).toEqual(['credits_50', 'credits_150']);

    const mixed = buildPackages(PACKAGES, [
      ...PRODUCTS.slice(0, 3),
      product('credits_1000', 30_000_000, '$30', 'USD'),
    ]);
    expect(mixed.every((c) => !c.bestValue && c.savingsPercent === 0)).toBe(true);
  });
});

describe('satın alma akışı (token sunucuda doğrulanır)', () => {
  it("başarılı satın alma sunucuya doğrulatılır, hesap kimliği Play'e verilir", async () => {
    native.__billing.state.purchaseResult = {
      status: 'ok',
      purchases: [purchased('t-new', 'credits_150')],
    };
    jest.mocked(verifyPurchase).mockResolvedValue(status({ balance: 160 }));

    await expect(buyPackage('credits_150', status())).resolves.toBe('credited');

    expect(native.purchaseAsync).toHaveBeenCalledWith('credits_150', 'a'.repeat(64));
    expect(verifyPurchase).toHaveBeenCalledWith('credits_150', 't-new');
  });

  it('iptal, bekleyen ödeme ve sunucu bekliyor yanıtı', async () => {
    native.__billing.state.purchaseResult = { status: 'canceled', purchases: [] };
    await expect(buyPackage('credits_50', status())).resolves.toBe('canceled');

    native.__billing.state.purchaseResult = {
      status: 'ok',
      purchases: [{ ...purchased('t-p'), state: 'pending' }],
    };
    await expect(buyPackage('credits_50', status())).resolves.toBe('pending');

    native.__billing.state.purchaseResult = { status: 'ok', purchases: [purchased('t-q')] };
    jest.mocked(verifyPurchase).mockRejectedValue(new ApiError(409, 'purchase_pending'));
    await expect(buyPackage('credits_50', status())).resolves.toBe('pending');
  });

  it('yarım kalan satın alma (zaten sahip) önce tamamlanır', async () => {
    native.__billing.state.purchaseResult = { status: 'alreadyOwned', purchases: [] };
    native.__billing.state.unconsumed = [purchased('t-old')];
    jest.mocked(restorePurchases).mockResolvedValue(status({ balance: 60 }));

    await expect(buyPackage('credits_50', status())).resolves.toBe('credited');
    expect(restorePurchases).toHaveBeenCalledWith([
      { productId: 'credits_50', purchaseToken: 't-old' },
    ]);
  });

  it('geri yükleme: yarım satın alma yoksa sunucuya gidilmez; Play yoksa unavailable', async () => {
    await expect(restoreUnconsumed()).resolves.toBe('nothing');
    expect(restorePurchases).not.toHaveBeenCalled();

    jest.mocked(native.isBillingAvailable).mockReturnValueOnce(false);
    await expect(restoreUnconsumed()).resolves.toBe('unavailable');
  });

  it('açılışta yalnızca tamamlanmış (bekleyen olmayan) satın alımlar tamamlatılır', async () => {
    jest.mocked(restorePurchases).mockResolvedValue(status());

    await expect(
      completePurchases([purchased('t-a'), { ...purchased('t-b'), state: 'pending' }]),
    ).resolves.toBe(true);
    expect(restorePurchases).toHaveBeenCalledWith([
      { productId: 'credits_50', purchaseToken: 't-a' },
    ]);
    await expect(completePurchases([])).resolves.toBe(false);
  });
});

describe('mağaza ekranı (§7 Play politikası, §10 skeleton)', () => {
  it('paketler gelene kadar skeleton, sonra Play fiyatları, hak başı fiyat ve açık koşullar', async () => {
    let resolve: (s: CreditStatus) => void = () => undefined;
    jest.mocked(fetchCredits).mockReturnValue(new Promise((r) => (resolve = r)));

    await renderWithProviders(<StoreScreen />);
    expect(screen.getByTestId('store-skeleton')).toBeTruthy();

    await act(async () => resolve(status()));
    await waitFor(() => expect(screen.getByTestId('store-package-credits_1000')).toBeTruthy());

    expect(screen.getByTestId('store-price-credits_50').props.children).toBe('₺100,00');
    expect(screen.getByTestId('store-best-credits_1000')).toBeTruthy();
    expect(screen.getByText('%50 tasarruf')).toBeTruthy();
    expect(screen.getByTestId('store-balance').props.children).toBe('10 mesaj hakkı');
    const disclosure = String(screen.getByTestId('store-disclosure').props.children);
    expect(disclosure).toContain('süresi dolmaz');
    expect(disclosure).toContain('Yalnızca başarılı üretim hak düşer');
    expect(disclosure).toContain('Google Play iade politikasına');
  });

  it('pakete basınca satın alınır, bakiye yenilenir ve mesaj gösterilir', async () => {
    jest.mocked(fetchCredits).mockResolvedValue(status());
    native.__billing.state.purchaseResult = {
      status: 'ok',
      purchases: [purchased('t-buy', 'credits_500')],
    };
    jest.mocked(verifyPurchase).mockResolvedValue(status({ balance: 510 }));

    await renderWithProviders(<StoreScreen />);
    await waitFor(() => expect(screen.getByTestId('store-package-credits_500')).toBeTruthy());
    await fireEvent.press(screen.getByTestId('store-package-credits_500'));

    await waitFor(() =>
      expect(screen.getByTestId('store-message').props.children).toBe('Hakların hesabına eklendi.'),
    );
    expect(verifyPurchase).toHaveBeenCalledWith('credits_500', 't-buy');
  });

  it('Play paket döndürmezse hata görünümü; koyu tema ve İngilizce çalışır', async () => {
    jest.mocked(fetchCredits).mockResolvedValue(status({ balance: -50 }));
    native.__billing.state.products = [];
    const first = await renderWithProviders(<StoreScreen />);
    await waitFor(() => expect(screen.getByTestId('error-view')).toBeTruthy());
    expect(String(screen.getByTestId('store-balance').props.children)).toContain('-50');
    first.unmount();

    kv.setString(prefKeys.themePreference, 'dark');
    await act(() => changeLanguage('en'));
    native.__billing.state.products = PRODUCTS;
    await renderWithProviders(<StoreScreen />);
    await waitFor(() => expect(screen.getByTestId('store-package-credits_50')).toBeTruthy());
    expect(screen.getByText('Best value')).toBeTruthy();
  });
});
