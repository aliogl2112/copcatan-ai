import { act, fireEvent, screen, waitFor } from '@testing-library/react-native';
import { router, useLocalSearchParams } from 'expo-router';

import type { MeResponse } from '../src/api/types';
import HomeScreen from '../src/app/index';
import SettingsScreen from '../src/app/settings';
import TourScreen from '../src/app/tour';
import { authorizedRequest, fetchMe } from '../src/auth/authApi';
import { changeLanguage } from '../src/i18n';
import { kv, prefKeys } from '../src/storage/kv';
import { MOCK_LOADING_MS } from '../src/tour/MockScenes';
import { TOUR_STEPS } from '../src/tour/steps';
import { shouldAutoStartTour } from '../src/tour/tourState';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
  useLocalSearchParams: jest.fn(() => ({})),
}));

jest.mock('../src/auth/authApi', () => {
  class SessionExpiredError extends Error {}
  return {
    SessionExpiredError,
    fetchMe: jest.fn(),
    authorizedRequest: jest.fn(async () => undefined),
    signOut: jest.fn(async () => undefined),
  };
});

function me(tourCompleted?: boolean): MeResponse {
  return {
    id: 'u',
    adultConfirmedAt: null,
    termsVersion: null,
    createdAt: '2026-11-29T00:00:00Z',
    preferences: {
      language: null,
      theme: null,
      detectMessageLanguage: false,
      ...(tourCompleted === undefined ? {} : { tourCompleted }),
    },
  };
}

const hidden = { includeHiddenElements: true } as const;

async function tapNext(times: number) {
  for (let i = 0; i < times; i++) await fireEvent.press(screen.getByTestId('tour-next'));
}

beforeEach(async () => {
  jest.clearAllMocks();
  kv.remove(prefKeys.tourCompleted);
  kv.remove(prefKeys.preferencesSyncPending);
  jest.mocked(fetchMe).mockReturnValue(new Promise(() => undefined));
  await act(() => changeLanguage('tr'));
});

describe('Spotlight Tour (§9)', () => {
  it('8 adım (profil şimdilik kapalı); sayaç, İleri ve Geri çalışır', async () => {
    expect(TOUR_STEPS).toHaveLength(8);
    await renderWithProviders(<TourScreen />);
    expect(screen.getByTestId('tour-counter')).toHaveTextContent('1/8');
    expect(screen.getByTestId('tour-title')).toHaveTextContent('çöpçatan.ai ne yapar?');
    expect(screen.queryByTestId('tour-back')).toBeNull();

    await tapNext(1);
    expect(screen.getByTestId('tour-counter')).toHaveTextContent('2/8');
    expect(screen.getByTestId('tour-title')).toHaveTextContent('Başlat ve yüzen baloncuk');
    await fireEvent.press(screen.getByTestId('tour-back'));
    expect(screen.getByTestId('tour-counter')).toHaveTextContent('1/8');
  });

  it('sayaç TalkBack için okunur etiket taşır, örnek sahne erişilebilirlikten gizli', async () => {
    await renderWithProviders(<TourScreen />);
    expect(screen.getByTestId('tour-counter').props.accessibilityLabel).toBe('Adım 1 / 8');
    expect(screen.getByTestId('tour-title').props.accessibilityRole).toBe('header');
    expect(screen.getByTestId('tour-balloon').props.accessibilityViewIsModal).toBe(true);
  });

  it('Atla turu tamamlar: yerelde işaretlenir, sunucuya yazılır, ana ekrana dönülür', async () => {
    await renderWithProviders(<TourScreen />);
    await fireEvent.press(screen.getByTestId('tour-skip'));

    expect(kv.getString(prefKeys.tourCompleted)).toBe('1');
    expect(router.replace).toHaveBeenCalledWith('/');
    await waitFor(() =>
      expect(authorizedRequest).toHaveBeenCalledWith('/v1/me/preferences', {
        method: 'PATCH',
        body: expect.objectContaining({ tourCompleted: true }),
      }),
    );
  });

  it('Ayarlar’dan tekrar izlemede Bitir bir önceki ekrana döner', async () => {
    jest.mocked(useLocalSearchParams).mockReturnValue({ replay: '1' });
    await renderWithProviders(<TourScreen />);
    await tapNext(7);
    expect(screen.getByTestId('tour-counter')).toHaveTextContent('8/8');
    expect(screen.queryByTestId('tour-skip')).toBeNull();

    await fireEvent.press(screen.getByTestId('tour-finish'));
    expect(router.back).toHaveBeenCalledTimes(1);
    expect(router.replace).not.toHaveBeenCalled();
  });

  it('dil değişince açık tur anında güncellenir', async () => {
    await renderWithProviders(<TourScreen />);
    await act(() => changeLanguage('en'));
    expect(screen.getByTestId('tour-title')).toHaveTextContent('What does çöpçatan.ai do?');
    expect(screen.getByTestId('tour-next')).toHaveTextContent('Next');
  });

  it('örnek kart adımında önce skeleton, sonra üç ton kartı', async () => {
    jest.useFakeTimers();
    try {
      await renderWithProviders(<TourScreen />);
      await tapNext(5);
      expect(screen.getByTestId('tour-title')).toHaveTextContent('Üç ton kartı');
      // Örnek sahne TalkBack'ten gizlidir; yalnızca balon okunur.
      expect(screen.queryByTestId('skeleton-region')).toBeNull();
      expect(screen.getByTestId('skeleton-region', hidden)).toBeTruthy();
      await act(() => jest.advanceTimersByTime(MOCK_LOADING_MS));
      expect(screen.queryByTestId('skeleton-region', hidden)).toBeNull();
      expect(screen.getByTestId('tour-sample-2', hidden)).toBeTruthy();
    } finally {
      jest.useRealTimers();
    }
  });
});

describe('turun otomatik açılması', () => {
  it('yalnızca sunucu açıkça tamamlanmadı derse ve yerelde de tamamlanmadıysa', () => {
    expect(shouldAutoStartTour(undefined)).toBe(false);
    expect(shouldAutoStartTour(false)).toBe(true);
    kv.setString(prefKeys.tourCompleted, '1');
    expect(shouldAutoStartTour(false)).toBe(false);
  });

  it('sunucu tamamlandı diyorsa yerel işaret yazılır (yeni kurulum, başka cihaz)', () => {
    expect(shouldAutoStartTour(true)).toBe(false);
    expect(kv.getString(prefKeys.tourCompleted)).toBe('1');
  });

  it('girişten sonra ana ekran turu açar; tamamlandıysa açmaz', async () => {
    jest.mocked(fetchMe).mockResolvedValue(me(false));
    const first = await renderWithProviders(<HomeScreen />);
    await waitFor(() => expect(router.replace).toHaveBeenCalledWith('/tour'));
    await first.unmount();

    jest.mocked(router.replace).mockClear();
    jest.mocked(fetchMe).mockResolvedValue(me(true));
    await renderWithProviders(<HomeScreen />);
    expect(await screen.findByTestId('member-since')).toBeTruthy();
    expect(router.replace).not.toHaveBeenCalledWith('/tour');
  });

  it('Ayarlar’daki "Öğreticiyi tekrar göster" turu açar', async () => {
    await renderWithProviders(<SettingsScreen />);
    await fireEvent.press(screen.getByTestId('settings-replay-tour'));
    expect(router.push).toHaveBeenCalledWith('/tour?replay=1');
  });
});
