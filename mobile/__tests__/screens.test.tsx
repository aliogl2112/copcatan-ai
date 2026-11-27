import { act, fireEvent, screen, waitFor } from '@testing-library/react-native';
import { router } from 'expo-router';

import AgeGateScreen from '../src/app/age-gate';
import HomeScreen from '../src/app/index';
import SettingsScreen from '../src/app/settings';
import SignInScreen from '../src/app/sign-in';
import { ApiError } from '../src/api/http';
import type { MeResponse } from '../src/api/types';
import { fetchMe } from '../src/auth/authApi';
import { useSession } from '../src/auth/session';
import { changeLanguage } from '../src/i18n';
import { kv, prefKeys } from '../src/storage/kv';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
}));

jest.mock('../src/billing/billingApi', () => ({
  subscriptionQueryKey: ['subscription'],
  fetchSubscriptionStatus: jest.fn(async () => ({
    status: 'trial',
    entitled: true,
    plan: 'weekly',
    expiresAt: '2026-12-04T10:00:00Z',
    autoRenewing: true,
    quota: { limit: 15, remaining: 12, periodEndsAt: '2026-12-04T10:00:00Z', isTrial: true },
    productId: 'cop_premium',
    packageName: 'ai.copcatan.app',
    obfuscatedAccountId: 'a'.repeat(64),
  })),
  verifyPurchase: jest.fn(),
  restorePurchases: jest.fn(),
}));

jest.mock('../src/auth/authApi', () => {
  class SessionExpiredError extends Error {}
  return {
    SessionExpiredError,
    fetchMe: jest.fn(),
    reportAgeGateDenied: jest.fn(async () => undefined),
    signInWithGoogle: jest.fn(async () => undefined),
    signOut: jest.fn(async () => undefined),
  };
});

const submitAge = jest.fn(async () => undefined);
const signIn = jest.fn(async () => undefined);

beforeEach(async () => {
  jest.clearAllMocks();
  await act(() => changeLanguage('tr'));
  useSession.setState({ status: 'ageGate', submitAge, signIn });
});

async function enterDate(day: string, month: string, year: string) {
  await fireEvent.changeText(screen.getByTestId('age-gate-day'), day);
  await fireEvent.changeText(screen.getByTestId('age-gate-month'), month);
  await fireEvent.changeText(screen.getByTestId('age-gate-year'), year);
  await fireEvent.press(screen.getByTestId('age-gate-submit'));
}

describe('yaş kapısı ekranı (§4.6)', () => {
  it('nötr: yönlendirici "18 yaşından büyük müsün?" sorusu yok', async () => {
    await renderWithProviders(<AgeGateScreen />);
    expect(screen.getByText('Doğum tarihin')).toBeTruthy();
    expect(screen.queryByText(/18/)).toBeNull();
  });

  it('yetişkin tarih → submitAge(true)', async () => {
    await renderWithProviders(<AgeGateScreen />);
    await enterDate('1', '1', '1990');
    await waitFor(() => expect(submitAge).toHaveBeenCalledWith(true));
  });

  it('18 altı tarih → submitAge(false)', async () => {
    const year = String(new Date().getFullYear() - 10);
    await renderWithProviders(<AgeGateScreen />);
    await enterDate('1', '1', year);
    await waitFor(() => expect(submitAge).toHaveBeenCalledWith(false));
  });

  it('geçersiz tarih hata gösterir, gönderilmez', async () => {
    await renderWithProviders(<AgeGateScreen />);
    await enterDate('31', '2', '1990');
    expect(await screen.findByTestId('age-gate-error')).toHaveTextContent('Geçerli bir tarih gir.');
    expect(submitAge).not.toHaveBeenCalled();
  });

  it('yalnızca rakam kabul edilir', async () => {
    await renderWithProviders(<AgeGateScreen />);
    await fireEvent.changeText(screen.getByTestId('age-gate-day'), '1a');
    expect(screen.getByTestId('age-gate-day').props.value).toBe('1');
  });
});

describe('giriş ekranı (§7)', () => {
  it('koşullar ve 18+ beyanı onaylanmadan düğme pasif', async () => {
    await renderWithProviders(<SignInScreen />);
    expect(screen.getByTestId('sign-in-google')).toBeDisabled();
    await fireEvent.press(screen.getByTestId('sign-in-terms'));
    expect(screen.getByTestId('sign-in-google')).toBeDisabled();
    await fireEvent.press(screen.getByTestId('sign-in-adult'));
    expect(screen.getByTestId('sign-in-google')).toBeEnabled();
  });

  it('hata kullanıcı diline çevrilmiş mesajla gösterilir', async () => {
    signIn.mockRejectedValueOnce(new ApiError(403, 'integrity_device'));
    await renderWithProviders(<SignInScreen />);
    await fireEvent.press(screen.getByTestId('sign-in-terms'));
    await fireEvent.press(screen.getByTestId('sign-in-adult'));
    await fireEvent.press(screen.getByTestId('sign-in-google'));
    expect(await screen.findByTestId('sign-in-error')).toHaveTextContent(
      /Cihaz doğrulaması başarısız/,
    );
  });

  it('age_restricted yanıtı cihazı kilitler', async () => {
    signIn.mockRejectedValueOnce(new ApiError(403, 'age_restricted'));
    await renderWithProviders(<SignInScreen />);
    await fireEvent.press(screen.getByTestId('sign-in-terms'));
    await fireEvent.press(screen.getByTestId('sign-in-adult'));
    await fireEvent.press(screen.getByTestId('sign-in-google'));
    await waitFor(() => expect(useSession.getState().status).toBe('ageLocked'));
  });
});

describe('ana ekran (§10 skeleton)', () => {
  beforeEach(() => jest.useFakeTimers());
  afterEach(() => jest.useRealTimers());

  it('profil beklenirken skeleton, gelince içerik', async () => {
    let resolve: (v: MeResponse) => void = () => undefined;
    jest.mocked(fetchMe).mockReturnValue(
      new Promise<MeResponse>((r) => {
        resolve = r;
      }),
    );
    await renderWithProviders(<HomeScreen />);
    await act(() => jest.advanceTimersByTime(200));
    expect(screen.getByTestId('skeleton-region')).toBeTruthy();
    expect(screen.getAllByTestId('skeleton').length).toBeGreaterThan(0);

    await act(async () => {
      resolve({
        id: 'u',
        adultConfirmedAt: null,
        termsVersion: null,
        createdAt: '2026-11-27T00:00:00Z',
        preferences: { language: null, theme: null, detectMessageLanguage: false },
      });
    });
    // TanStack Query bildirimleri zamanlayıcıyla toplanır; sahte saatte ilerletilir.
    await act(() => jest.runOnlyPendingTimers());
    expect(screen.queryByTestId('skeleton-region')).toBeNull();
    expect(screen.getByTestId('member-since')).toHaveTextContent(/2026/);
  });

  it('hata durumunda "Tekrar dene"', async () => {
    jest.mocked(fetchMe).mockRejectedValue(new Error('500'));
    await renderWithProviders(<HomeScreen />);
    expect(await screen.findByTestId('error-view')).toBeTruthy();
  });
});

describe('ayarlar', () => {
  it('Geri düğmesi önceki sayfaya, geçmiş yoksa ana ekrana döner', async () => {
    await renderWithProviders(<SettingsScreen />);
    expect(screen.getByText('← Geri')).toBeTruthy();

    await fireEvent.press(screen.getByTestId('back'));
    expect(router.back).toHaveBeenCalledTimes(1);

    jest.mocked(router.canGoBack).mockReturnValueOnce(false);
    await fireEvent.press(screen.getByTestId('back'));
    expect(router.replace).toHaveBeenCalledWith('/');
  });

  it('tema seçimi anında uygulanır ve saklanır', async () => {
    await renderWithProviders(<SettingsScreen />);
    await fireEvent.press(screen.getByTestId('theme-dark'));
    expect(kv.getString(prefKeys.themePreference)).toBe('dark');
    expect(screen.getByTestId('theme-dark').props.accessibilityState).toMatchObject({
      selected: true,
    });
  });

  it('dil seçimi ekranı yeniden başlatmadan çevirir', async () => {
    await renderWithProviders(<SettingsScreen />);
    expect(screen.getByText('Ayarlar')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('language-en'));
    expect(screen.getByText('Settings')).toBeTruthy();
  });
});
