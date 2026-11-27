import { act, waitFor } from '@testing-library/react-native';
import { Text } from 'react-native';

import * as overlay from '../modules/overlay';
import { fetchCredits, type CreditStatus } from '../src/billing/billingApi';
import { overlayCreditValue, useOverlayCreditsBridge } from '../src/overlay/creditsBridge';
import { renderWithProviders } from './helpers/render';

jest.mock('../src/billing/billingApi', () => ({
  creditsQueryKey: ['credits'],
  fetchCredits: jest.fn(),
}));

type OverlayMock = typeof overlay & {
  __overlay: { listeners: Record<string, ((event: unknown) => void)[]> };
};
const native = overlay as OverlayMock;

const status = (over: Partial<CreditStatus> = {}): CreditStatus => ({
  balance: 7,
  unlimited: false,
  packages: [],
  costs: { analyze: 1, refine: 1, freeRefinesPerAnalysis: 3, profileTiers: [] },
  packageName: 'ai.copcatan.app',
  obfuscatedAccountId: 'a'.repeat(64),
  ...over,
});

function Bridge({ signedIn }: { signedIn: boolean }) {
  useOverlayCreditsBridge(signedIn);
  return <Text>köprü</Text>;
}

beforeEach(() => {
  jest.clearAllMocks();
  native.__overlay.listeners.onCreditsRequest = [];
});

describe('overlay kalan hak köprüsü (§2.3, §7)', () => {
  it('sınırsız modda ve bilinmiyorken gösterilmez, borç olduğu gibi gösterilir', () => {
    expect(overlayCreditValue(undefined)).toBeNull();
    expect(overlayCreditValue(status({ unlimited: true }))).toBeNull();
    expect(overlayCreditValue(status({ balance: -50 }))).toBe(-50);
  });

  it('bakiyeyi native belleğe iter; overlay isteyince sunucudan yeniden okur', async () => {
    jest
      .mocked(fetchCredits)
      .mockResolvedValueOnce(status({ balance: 7 }))
      .mockResolvedValueOnce(status({ balance: 6 }));
    renderWithProviders(<Bridge signedIn />);

    await waitFor(() => expect(overlay.setOverlayCreditBalance).toHaveBeenLastCalledWith(7));
    await act(async () =>
      native.__overlay.listeners.onCreditsRequest?.forEach((l) => l(undefined)),
    );
    await waitFor(() => expect(overlay.setOverlayCreditBalance).toHaveBeenLastCalledWith(6));
    expect(fetchCredits).toHaveBeenCalledTimes(2);
  });

  it('girişsizken bakiye istenmez ve panelde gösterilmez', async () => {
    renderWithProviders(<Bridge signedIn={false} />);
    await waitFor(() => expect(overlay.setOverlayCreditBalance).toHaveBeenLastCalledWith(null));
    expect(fetchCredits).not.toHaveBeenCalled();
    expect(overlay.addCreditsRequestListener).not.toHaveBeenCalled();
  });
});
