import { act, fireEvent, screen } from '@testing-library/react-native';
import { router } from 'expo-router';

import * as overlay from '../modules/overlay';
import CaptureConsentScreen from '../src/app/capture-consent';
import HomeScreen from '../src/app/index';
import SettingsScreen from '../src/app/settings';
import { authorizedRequest, fetchMe } from '../src/auth/authApi';
import { saveTokens, clearTokens } from '../src/auth/tokenStore';
import { changeLanguage } from '../src/i18n';
import {
  acceptCaptureConsent,
  hasCaptureConsent,
  isConsentSyncPending,
  syncConsents,
} from '../src/overlay/consent';
import { useOverlaySession } from '../src/overlay/overlaySession';
import { syncPreferences } from '../src/preferences/preferences';
import { kv, prefKeys } from '../src/storage/kv';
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
    refreshTokens: jest.fn(async () => undefined),
    signOut: jest.fn(async () => undefined),
  };
});

type OverlayMock = typeof overlay & {
  __overlay: { state: { canDraw: boolean; active: boolean; startResult: string } };
};
const native = overlay as OverlayMock;

beforeEach(async () => {
  jest.clearAllMocks();
  native.__overlay.state.canDraw = true;
  native.__overlay.state.active = false;
  native.__overlay.state.startResult = 'started';
  kv.remove(prefKeys.captureConsentVersion);
  kv.remove(prefKeys.preferencesSyncPending);
  kv.remove(prefKeys.consentSyncPending);
  useOverlaySession.setState({ status: 'inactive', notice: null, overlayPermission: true });
  jest.mocked(fetchMe).mockReturnValue(new Promise(() => undefined));
  await act(() => changeLanguage('tr'));
});

describe('Başlat akışı (§2, §3)', () => {
  it('rıza yoksa önce tam ekran açıklamaya gider, oturum başlamaz', async () => {
    await renderWithProviders(<HomeScreen />);
    await fireEvent.press(screen.getByTestId('overlay-start'));
    expect(router.push).toHaveBeenCalledWith('/capture-consent');
    expect(overlay.startSessionAsync).not.toHaveBeenCalled();
  });

  it('rıza onayı sürümü saklar ve oturumu başlatır; reddetmek başlatmaz', async () => {
    await renderWithProviders(<CaptureConsentScreen />);
    await fireEvent.press(screen.getByTestId('consent-decline'));
    expect(hasCaptureConsent()).toBe(false);
    expect(overlay.startSessionAsync).not.toHaveBeenCalled();

    await fireEvent.press(screen.getByTestId('consent-accept'));
    await act(async () => undefined);
    expect(hasCaptureConsent()).toBe(true);
    expect(overlay.startSessionAsync).toHaveBeenCalledTimes(1);
    expect(useOverlaySession.getState().status).toBe('active');
    // KVKK açık rızası sunucuya da yazılır (ADR-048).
    expect(authorizedRequest).toHaveBeenCalledWith('/v1/me/consents', {
      method: 'POST',
      body: {
        version: 'capture-2026-11',
        types: ['screen_capture', 'ai_processing', 'cross_border_transfer'],
      },
    });
    expect(isConsentSyncPending()).toBe(false);
  });

  it('rıza sunucuya yazılamazsa bekler, sonraki eşitlemede gönderilir', async () => {
    jest.mocked(authorizedRequest).mockRejectedValueOnce(new Error('ağ'));
    await acceptCaptureConsent();
    expect(isConsentSyncPending()).toBe(true);

    await syncConsents();
    expect(isConsentSyncPending()).toBe(false);
    expect(authorizedRequest).toHaveBeenCalledTimes(2);
  });

  it('overlay izni yoksa açıklama kartı ve ayar sayfası düğmesi', async () => {
    acceptCaptureConsent();
    native.__overlay.state.canDraw = false;
    await renderWithProviders(<HomeScreen />);
    await fireEvent.press(screen.getByTestId('overlay-start'));
    expect(screen.getByTestId('overlay-permission')).toBeTruthy();
    expect(overlay.startSessionAsync).not.toHaveBeenCalled();
    await fireEvent.press(screen.getByTestId('overlay-permission-open'));
    expect(overlay.openOverlaySettings).toHaveBeenCalled();
  });

  it('başlayınca Durdur görünür; Durdur oturumu bitirir', async () => {
    acceptCaptureConsent();
    await renderWithProviders(<HomeScreen />);
    await fireEvent.press(screen.getByTestId('overlay-start'));
    expect(screen.getByTestId('overlay-stop')).toBeTruthy();
    await fireEvent.press(screen.getByTestId('overlay-stop'));
    expect(overlay.stopSession).toHaveBeenCalled();
    expect(screen.getByTestId('overlay-start')).toBeTruthy();
  });

  it('ekran okuma onayı iptal edilirse bilgi verilir', async () => {
    acceptCaptureConsent();
    native.__overlay.state.startResult = 'canceled';
    await renderWithProviders(<HomeScreen />);
    await fireEvent.press(screen.getByTestId('overlay-start'));
    expect(screen.getByTestId('overlay-notice')).toHaveTextContent(/izin/);
    expect(useOverlaySession.getState().status).toBe('inactive');
  });
});

describe('tercihler (§10, §13)', () => {
  it('dil değişimi anında ağ isteği yapmaz; Ayarlar kapanınca tek PATCH gider', async () => {
    const view = await renderWithProviders(<SettingsScreen />);
    await fireEvent.press(screen.getByTestId('language-en'));
    await fireEvent.press(screen.getByTestId('theme-dark'));
    await fireEvent.press(screen.getByTestId('detect-message-language'));
    expect(authorizedRequest).not.toHaveBeenCalled();
    expect(overlay.setOverlayDetectMessageLanguage).toHaveBeenCalledWith(true);

    await act(async () => view.unmount());
    expect(authorizedRequest).toHaveBeenCalledTimes(1);
    expect(authorizedRequest).toHaveBeenCalledWith('/v1/me/preferences', {
      method: 'PATCH',
      body: { language: 'en', theme: 'dark', detectMessageLanguage: true },
    });
    expect(kv.getString(prefKeys.preferencesSyncPending)).toBeUndefined();
  });

  it('PATCH başarısızsa bekleyen işaret kalır, değişiklik yoksa istek yok', async () => {
    await syncPreferences();
    expect(authorizedRequest).not.toHaveBeenCalled();

    kv.setString(prefKeys.preferencesSyncPending, '1');
    jest.mocked(authorizedRequest).mockRejectedValueOnce(new Error('ağ'));
    await syncPreferences();
    expect(kv.getString(prefKeys.preferencesSyncPending)).toBe('1');
  });
});

describe('overlay token köprüsü (ADR-030)', () => {
  it('yalnızca access token native belleğe iter, çıkışta silinir', async () => {
    await saveTokens(
      {
        accessToken: 'erisim',
        tokenType: 'Bearer',
        expiresIn: 900,
        refreshToken: 'yenileme',
        refreshExpiresIn: 1000,
        userId: 'u',
        isNewUser: false,
      },
      1_000,
    );
    expect(overlay.setOverlayAccessToken).toHaveBeenCalledWith('erisim', 901_000);
    const pushed = jest.mocked(overlay.setOverlayAccessToken).mock.calls.flat();
    expect(pushed).not.toContain('yenileme');

    await clearTokens();
    expect(overlay.setOverlayAccessToken).toHaveBeenLastCalledWith(null, 0);
  });
});
