import { act, screen } from '@testing-library/react-native';

import CreditHistoryScreen from '../src/app/credit-history';
import { fetchCredits, fetchLedger, type CreditStatus } from '../src/billing/billingApi';
import { CreditsCard } from '../src/billing/CreditsCard';
import { changeLanguage } from '../src/i18n';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
}));

jest.mock('../src/billing/billingApi', () => ({
  creditsQueryKey: ['credits'],
  fetchCredits: jest.fn(),
  fetchLedger: jest.fn(),
}));

const status = (over: Partial<CreditStatus> = {}): CreditStatus => ({
  balance: 10,
  unlimited: false,
  packages: [],
  costs: { analyze: 1, refine: 1, freeRefinesPerAnalysis: 3, profileTiers: [] },
  packageName: 'ai.copcatan.app',
  obfuscatedAccountId: 'a'.repeat(64),
  ...over,
});

beforeEach(async () => {
  jest.clearAllMocks();
  await act(() => changeLanguage('tr'));
});

describe('bakiye kartı (§2 ana ekran)', () => {
  it.each([
    [30, false, '30 mesaj hakkı'],
    [-100, false, 'Bakiyen eksi (-100). Yeni öneri üretmek için hak satın alman gerekiyor.'],
    [0, true, 'Geliştirme modu: hak düşmez'],
  ])('bakiye %i, sınırsız %s', async (balance, unlimited, text) => {
    jest.mocked(fetchCredits).mockResolvedValue(status({ balance, unlimited }));
    await renderWithProviders(<CreditsCard />);

    expect((await screen.findByTestId('credits-balance')).props.children).toBe(text);
    expect(screen.queryByTestId('credits-buy') === null).toBe(unlimited);
  });
});

describe('hak geçmişi', () => {
  it('hareketleri işaretiyle listeler', async () => {
    jest.mocked(fetchLedger).mockResolvedValue([
      { kind: 'consume', delta: -1, createdAt: '2026-11-27T10:00:00Z' },
      { kind: 'purchase', delta: 50, createdAt: '2026-11-26T10:00:00Z' },
      { kind: 'welcome', delta: 10, createdAt: '2026-11-25T10:00:00Z' },
    ]);
    await renderWithProviders(<CreditHistoryScreen />);

    expect(await screen.findAllByTestId('ledger-entry')).toHaveLength(3);
    expect(screen.getByText('Mesaj üretimi')).toBeTruthy();
    expect(screen.getByText('+50')).toBeTruthy();
    expect(screen.getByText('-1')).toBeTruthy();
  });
});
