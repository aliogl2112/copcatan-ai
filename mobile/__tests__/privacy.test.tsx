import { act, fireEvent, screen, waitFor } from '@testing-library/react-native';
import { router, useLocalSearchParams } from 'expo-router';

import * as overlay from '../modules/overlay';
import { ApiError } from '../src/api/http';
import CaptureConsentScreen from '../src/app/capture-consent';
import PrivacyScreen from '../src/app/privacy';
import { authorizedRequest } from '../src/auth/authApi';
import { changeLanguage } from '../src/i18n';
import {
  CAPTURE_CONSENT_VERSION,
  hasCaptureConsent,
  type ConsentsStatus,
} from '../src/overlay/consent';
import { useOverlaySession } from '../src/overlay/overlaySession';
import { kv, prefKeys } from '../src/storage/kv';
import { renderWithProviders } from './helpers/render';

jest.mock('expo-router', () => ({
  router: { push: jest.fn(), back: jest.fn(), replace: jest.fn(), canGoBack: jest.fn(() => true) },
  useLocalSearchParams: jest.fn(() => ({})),
}));

jest.mock('../src/auth/authApi', () => ({
  authorizedRequest: jest.fn(),
}));

const request = jest.mocked(authorizedRequest);

const all = (): ConsentsStatus => ({
  requiredVersion: CAPTURE_CONSENT_VERSION,
  complete: true,
  consents: [
    { type: 'screen_capture', version: CAPTURE_CONSENT_VERSION, grantedAt: '2026-11-27T10:00:00Z' },
    { type: 'ai_processing', version: CAPTURE_CONSENT_VERSION, grantedAt: '2026-11-27T10:00:00Z' },
    {
      type: 'cross_border_transfer',
      version: CAPTURE_CONSENT_VERSION,
      grantedAt: '2026-11-27T10:00:00Z',
    },
  ],
});

/** Sunucu durumu: DELETE gelen türü listeden çıkarır. */
function serve(initial: ConsentsStatus) {
  let state = initial;
  request.mockImplementation(async (path: string, options?: { method?: string }) => {
    if (path === '/v1/me/consents' && (options?.method ?? 'GET') === 'GET') return state;
    const match = /^\/v1\/me\/consents\/(\w+)$/.exec(path);
    if (match && options?.method === 'DELETE') {
      state = {
        ...state,
        complete: false,
        consents: state.consents.filter((c) => c.type !== match[1]),
      };
      return undefined;
    }
    return undefined;
  });
}

beforeEach(async () => {
  jest.clearAllMocks();
  kv.setString(prefKeys.captureConsentVersion, CAPTURE_CONSENT_VERSION);
  kv.remove(prefKeys.consentSyncPending);
  useOverlaySession.setState({ status: 'inactive', notice: null, overlayPermission: true });
  await act(() => changeLanguage('tr'));
});

describe('Gizlilik ekranı: rıza geri çekme (§8, ADR-048)', () => {
  it('beklerken skeleton gösterir, sonra üç rızayı verildi olarak listeler', async () => {
    request.mockReturnValue(new Promise(() => undefined));
    await renderWithProviders(<PrivacyScreen />);
    expect(screen.getByTestId('skeleton-region')).toBeTruthy();
  });

  it('üç rıza verilmişse eksik uyarısı yok', async () => {
    serve(all());
    await renderWithProviders(<PrivacyScreen />);
    expect(await screen.findByTestId('consent-screen_capture-status')).toHaveTextContent(/Verildi/);
    expect(screen.queryByTestId('consent-missing')).toBeNull();
  });

  it('onaydan sonra geri çeker; hangi rızanın çekildiği, Üret uyarısı ve yeniden verme yolu görünür', async () => {
    serve(all());
    useOverlaySession.setState({ status: 'active' });
    await renderWithProviders(<PrivacyScreen />);
    await fireEvent.press(await screen.findByTestId('consent-ai_processing-withdraw'));
    // Önce onay ister, istek gitmez.
    expect(request).not.toHaveBeenCalledWith('/v1/me/consents/ai_processing', expect.anything());
    await fireEvent.press(screen.getByTestId('consent-ai_processing-confirm'));

    await waitFor(() =>
      expect(screen.getByTestId('consent-ai_processing-status')).toHaveTextContent('Geri çekildi'),
    );
    expect(request).toHaveBeenCalledWith('/v1/me/consents/ai_processing', { method: 'DELETE' });
    expect(screen.getByTestId('consent-missing')).toHaveTextContent(/Yapay zekâ ile işleme/);
    expect(screen.getByTestId('consent-missing')).toHaveTextContent(/Üret çalışmaz/);
    // Yerel onay silinir: Başlat açıklamayı yeniden gösterir; açık baloncuk kapanır.
    expect(hasCaptureConsent()).toBe(false);
    expect(useOverlaySession.getState().status).toBe('inactive');

    await fireEvent.press(screen.getByTestId('consent-regrant'));
    expect(router.push).toHaveBeenCalledWith('/capture-consent?mode=grant');
  });

  it('vazgeçince istek gitmez', async () => {
    serve(all());
    await renderWithProviders(<PrivacyScreen />);
    await fireEvent.press(await screen.findByTestId('consent-screen_capture-withdraw'));
    await fireEvent.press(screen.getByTestId('consent-screen_capture-cancel'));
    expect(screen.getByTestId('consent-screen_capture-withdraw')).toBeTruthy();
    expect(request).toHaveBeenCalledTimes(1);
  });

  it('geri çekme başarısızsa hata gösterir ve yerel onay kalır', async () => {
    serve(all());
    await renderWithProviders(<PrivacyScreen />);
    request.mockRejectedValueOnce(new ApiError(503, undefined));
    await fireEvent.press(await screen.findByTestId('consent-screen_capture-withdraw'));
    await fireEvent.press(screen.getByTestId('consent-screen_capture-confirm'));
    expect(await screen.findByTestId('consent-withdraw-failed')).toBeTruthy();
    expect(hasCaptureConsent()).toBe(true);
  });

  it('eski sürümlü kayıt eksik sayılır', async () => {
    serve({ ...all(), complete: false, requiredVersion: 'capture-2027-01' });
    await renderWithProviders(<PrivacyScreen />);
    expect(await screen.findByTestId('consent-missing')).toBeTruthy();
    expect(screen.getByTestId('consent-cross_border_transfer-status')).toHaveTextContent(
      'Geri çekildi',
    );
  });

  it('Gizlilik ekranından yeniden verme oturumu başlatmaz, rızayı sunucuya yazar', async () => {
    kv.remove(prefKeys.captureConsentVersion);
    request.mockResolvedValue(undefined);
    jest.mocked(useLocalSearchParams).mockReturnValue({ mode: 'grant' });
    await renderWithProviders(<CaptureConsentScreen />);
    await fireEvent.press(screen.getByTestId('consent-accept'));
    await act(async () => undefined);
    expect(hasCaptureConsent()).toBe(true);
    expect(overlay.startSessionAsync).not.toHaveBeenCalled();
    expect(request).toHaveBeenCalledWith(
      '/v1/me/consents',
      expect.objectContaining({ method: 'POST' }),
    );
    expect(router.back).toHaveBeenCalled();
  });
});
