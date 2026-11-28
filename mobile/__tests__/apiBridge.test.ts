import * as overlay from '../modules/overlay';
import { getDeviceId } from '../src/auth/deviceId';
import { getIntegrityToken } from '../src/auth/integrity';
import { readConfig } from '../src/config';
import { configureSuggestionApi, initIntegrityBridge } from '../src/overlay/apiBridge';

jest.mock('../src/auth/integrity', () => ({ getIntegrityToken: jest.fn() }));
jest.mock('../src/auth/deviceId', () => ({ getDeviceId: jest.fn(async () => 'device-1') }));

type Listeners = Record<string, ((event: unknown) => void)[]>;
const listeners = (overlay as unknown as { __overlay: { listeners: Listeners } }).__overlay
  .listeners;
const integrity = jest.mocked(getIntegrityToken);

const flush = () => new Promise((resolve) => setImmediate(resolve));

describe('gerçek öneri istemcisi köprüsü (ADR-053)', () => {
  beforeEach(() => jest.clearAllMocks());

  it('uzak kaynak kapalıysa native ayar temizlenir', async () => {
    await configureSuggestionApi({ ...readConfig({}), remoteSuggestions: false });
    expect(overlay.configureOverlayApi).toHaveBeenCalledWith(null, null, null);
  });

  it('açıksa API adresi, cihaz kimliği ve imza anahtarı native’e iter', async () => {
    const app = {
      ...readConfig({ EXPO_PUBLIC_API_BASE_URL: 'https://api.test/' }),
      remoteSuggestions: true,
      envelopeSigningKey: 'spki-b64url',
    };
    await configureSuggestionApi(app);
    expect(getDeviceId).toHaveBeenCalled();
    expect(overlay.configureOverlayApi).toHaveBeenCalledWith(
      'https://api.test',
      'device-1',
      'spki-b64url',
    );
  });

  it('debug varsayılanı önizlemedir; yalnızca EXPO_PUBLIC_SUGGESTION_SOURCE=remote açar', () => {
    expect(readConfig({}).remoteSuggestions).toBe(false);
    expect(readConfig({ EXPO_PUBLIC_SUGGESTION_SOURCE: 'remote' }).remoteSuggestions).toBe(true);
  });

  it('Integrity isteğine özetle token üretip döner, hatada isteği reddeder', async () => {
    initIntegrityBridge();
    const emit = (event: unknown) => listeners.onIntegrityRequest?.forEach((l) => l(event));

    integrity.mockResolvedValueOnce('pi-token');
    emit({ id: 'a', requestHash: 'hash-a' });
    await flush();
    expect(integrity).toHaveBeenCalledWith('hash-a');
    expect(overlay.resolveOverlayIntegrity).toHaveBeenCalledWith('a', 'pi-token', true);

    integrity.mockRejectedValueOnce(new Error('play services'));
    emit({ id: 'b', requestHash: 'hash-b' });
    await flush();
    expect(overlay.resolveOverlayIntegrity).toHaveBeenCalledWith('b', null, false);
  });
});
