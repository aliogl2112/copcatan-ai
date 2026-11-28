import { createHash } from 'node:crypto';

import * as AppIntegrity from '@expo/app-integrity';

import { signInWithGoogleAsync } from '../modules/google-credential';
import { ApiError, NetworkError } from '../src/api/http';
import {
  authorizedRequest,
  refreshTokens,
  reportAgeGateDenied,
  requestAccountDeletion,
  SessionExpiredError,
  signInWithGoogle,
  signOut,
} from '../src/auth/authApi';
import { getDeviceId } from '../src/auth/deviceId';
import { config } from '../src/config';
import { classifySignInError } from '../src/auth/signInErrors';
import {
  clearTokens,
  isAccessFresh,
  loadTokens,
  resetTokenMemory,
  saveTokens,
} from '../src/auth/tokenStore';
import { secure, secureKeys } from '../src/storage/secure';

type Call = { url: string; init: RequestInit };

const calls: Call[] = [];
let responder: (call: Call) => Response;

function json(status: number, body: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

const tokenBody = (n: number) => ({
  accessToken: `access-${n}`,
  tokenType: 'Bearer',
  expiresIn: 900,
  refreshToken: `refresh-${n}`,
  refreshExpiresIn: 2_592_000,
  userId: '00000000-0000-0000-0000-000000000001',
  isNewUser: n === 1,
});

const header = (call: Call | undefined, name: string) =>
  (call?.init.headers as Record<string, string> | undefined)?.[name];

beforeEach(async () => {
  calls.length = 0;
  responder = () => json(500, { code: 'unexpected' });
  global.fetch = jest.fn(async (url: string | URL | Request, init?: RequestInit) => {
    const call = { url: String(url), init: init ?? {} };
    calls.push(call);
    return responder(call);
  }) as typeof fetch;
  await clearTokens();
  resetTokenMemory();
  jest.clearAllMocks();
});

describe('Google girişi (§7)', () => {
  it('Web client ID yoksa Google ve sunucu çağrılmadan "yapılandırılmamış"', async () => {
    const saved = config.googleWebClientId;
    config.googleWebClientId = '';
    try {
      const error = await signInWithGoogle().catch((e: unknown) => e);
      expect(classifySignInError(error)).toEqual({
        kind: 'message',
        key: 'signIn.errors.notConfigured',
      });
      expect(signInWithGoogleAsync).not.toHaveBeenCalled();
      expect(calls).toHaveLength(0);
    } finally {
      config.googleWebClientId = saved;
    }
  });

  it('nonce → Credential Manager → /v1/auth/google, istek özeti ve Play Integrity başlığıyla', async () => {
    responder = ({ url }) =>
      url.endsWith('/v1/auth/nonce')
        ? json(200, { nonce: 'server-nonce', expiresIn: 300 })
        : json(200, tokenBody(1));

    const tokens = await signInWithGoogle();

    expect(signInWithGoogleAsync).toHaveBeenCalledWith(
      'web-client.apps.googleusercontent.com',
      'server-nonce',
    );
    expect(calls.map((c) => c.url)).toEqual([
      'https://api.test/v1/auth/nonce',
      'https://api.test/v1/auth/google',
    ]);
    const google = calls[1];
    const body = String(google?.init.body);
    expect(JSON.parse(body)).toEqual({
      idToken: 'google-id-token',
      adultConfirmed: true,
      termsVersion: '2026-11-27',
      deviceSignal: 'a1b2c3d4e5f60718',
    });
    const deviceId = await getDeviceId();
    expect(header(google, 'X-Device-Id')).toBe(deviceId);
    const hash = createHash('sha256')
      .update(`POST\n/v1/auth/google\n${deviceId}\n${body}`, 'utf8')
      .digest('base64url');
    expect(AppIntegrity.prepareIntegrityTokenProviderAsync).toHaveBeenCalledWith('123456789');
    expect(header(google, 'X-Play-Integrity')).toBe(`integrity-token-for:${hash}`);
    // Nonce ucu Integrity istemez.
    expect(header(calls[0], 'X-Play-Integrity')).toBeUndefined();

    expect(tokens.refreshToken).toBe('refresh-1');
    await expect(secure.get(secureKeys.refreshToken)).resolves.toBe('refresh-1');
  });

  it('yaş kapısı reddi boş gövdeyle ve Integrity ile gider', async () => {
    responder = () => new Response(null, { status: 204 });
    await reportAgeGateDenied();
    const deviceId = await getDeviceId();
    const hash = createHash('sha256')
      .update(`POST\n/v1/auth/age-gate/deny\n${deviceId}\n`, 'utf8')
      .digest('base64url');
    expect(calls[0]?.init.body).toBeUndefined();
    expect(header(calls[0], 'X-Play-Integrity')).toBe(`integrity-token-for:${hash}`);
  });

  it('süresi dolan Integrity sağlayıcısı bir kez yeniden hazırlanır', async () => {
    const request = jest.mocked(AppIntegrity.requestIntegrityCheckAsync);
    request.mockRejectedValueOnce(
      Object.assign(new Error('expired'), { code: 'ERR_APP_INTEGRITY_PROVIDER_INVALID' }),
    );
    responder = () => new Response(null, { status: 204 });
    await reportAgeGateDenied();
    expect(request).toHaveBeenCalledTimes(2);
    expect(AppIntegrity.prepareIntegrityTokenProviderAsync).toHaveBeenCalledTimes(1);
  });
});

describe('token yenileme (ADR-014)', () => {
  it('eşzamanlı yenilemeler tek istekte birleşir', async () => {
    await saveTokens(tokenBody(1));
    responder = () => json(200, tokenBody(2));
    const [a, b] = await Promise.all([refreshTokens(), refreshTokens()]);
    expect(calls).toHaveLength(1);
    expect(JSON.parse(String(calls[0]?.init.body))).toEqual({ refreshToken: 'refresh-1' });
    expect(a.refreshToken).toBe('refresh-2');
    expect(b.refreshToken).toBe('refresh-2');
  });

  it('reddedilen refresh oturumu bitirir ve token’ları siler', async () => {
    await saveTokens(tokenBody(1));
    responder = () => json(401, { code: 'invalid_refresh_token' });
    await expect(refreshTokens()).rejects.toBeInstanceOf(SessionExpiredError);
    resetTokenMemory();
    await expect(loadTokens()).resolves.toBeNull();
  });

  it('süresi geçmiş access önce yenilenir; 401 sonrası bir kez yenileyip tekrar dener', async () => {
    await saveTokens(tokenBody(1), Date.now() - 3_600_000);
    let meCalls = 0;
    responder = ({ url }) => {
      if (url.endsWith('/v1/auth/refresh')) return json(200, tokenBody(calls.length + 1));
      meCalls += 1;
      return meCalls === 1 ? json(401, {}) : json(200, { ok: true });
    };
    await expect(authorizedRequest('/v1/me')).resolves.toEqual({ ok: true });
    const paths = calls.map((c) => new URL(c.url).pathname);
    expect(paths).toEqual(['/v1/auth/refresh', '/v1/me', '/v1/auth/refresh', '/v1/me']);
    expect(header(calls[3], 'Authorization')).toBe('Bearer access-4');
  });

  it('taze token için bitişe 30 sn pay bırakılır', () => {
    const now = 1_000_000;
    expect(
      isAccessFresh({ accessToken: 'a', refreshToken: 'r', accessExpiresAt: now + 31_000 }, now),
    ).toBe(true);
    expect(
      isAccessFresh({ accessToken: 'a', refreshToken: 'r', accessExpiresAt: now + 29_000 }, now),
    ).toBe(false);
  });

  it('çıkış sunucu hatasında da yerel token’ları siler', async () => {
    await saveTokens(tokenBody(1));
    responder = () => {
      throw new TypeError('network down');
    };
    await signOut();
    resetTokenMemory();
    await expect(loadTokens()).resolves.toBeNull();
  });
});

describe('hesap silme talebi (ADR-051)', () => {
  it('DELETE /v1/me kabul edilince yerel token’ları siler', async () => {
    await saveTokens(tokenBody(1));
    responder = () => json(202, undefined);
    await requestAccountDeletion();
    expect(calls).toHaveLength(1);
    expect(new URL(calls[0]!.url).pathname).toBe('/v1/me');
    expect(calls[0]?.init.method).toBe('DELETE');
    expect(header(calls[0], 'Authorization')).toBe('Bearer access-1');
    resetTokenMemory();
    await expect(loadTokens()).resolves.toBeNull();
  });

  it('talep sunucuya ulaşmazsa hata fırlatır ve oturum açık kalır', async () => {
    await saveTokens(tokenBody(1));
    responder = () => json(500, { code: 'unexpected' });
    await expect(requestAccountDeletion()).rejects.toBeInstanceOf(ApiError);
    resetTokenMemory();
    await expect(loadTokens()).resolves.not.toBeNull();
  });
});

describe('giriş hata eşlemesi', () => {
  it.each([
    [new NetworkError(), 'signIn.errors.network'],
    [new ApiError(403, 'integrity_device'), 'signIn.errors.integrity'],
    [new ApiError(403, 'account_deletion_pending'), 'signIn.errors.deletionPending'],
    [new ApiError(401, 'invalid_nonce'), 'signIn.errors.generic'],
    [Object.assign(new Error('x'), { code: 'ERR_GOOGLE_CANCELED' }), 'signIn.errors.canceled'],
    [
      Object.assign(new Error('x'), { code: 'ERR_GOOGLE_NO_CREDENTIAL' }),
      'signIn.errors.noCredential',
    ],
    [new Error('bilinmeyen'), 'signIn.errors.generic'],
  ])('%s → %s', (error, key) => {
    expect(classifySignInError(error)).toEqual({ kind: 'message', key });
  });

  it('age_restricted yerel kilide yönlendirir', () => {
    expect(classifySignInError(new ApiError(403, 'age_restricted'))).toEqual({
      kind: 'ageRestricted',
    });
  });
});
