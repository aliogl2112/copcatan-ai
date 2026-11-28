import {
  clearGoogleCredentialStateAsync,
  GoogleCredentialErrors,
  signInWithGoogleAsync,
} from '../../modules/google-credential';
import { getAndroidId } from '../../modules/billing';
import { ApiError, request } from '../api/http';
import type { GoogleSignInBody, MeResponse, NonceResponse, TokenResponse } from '../api/types';
import { config, TERMS_VERSION } from '../config';
import { clearTokens, isAccessFresh, loadTokens, saveTokens, type Tokens } from './tokenStore';

export class SessionExpiredError extends Error {
  constructor() {
    super('session_expired');
    this.name = 'SessionExpiredError';
  }
}

/** `/v1/auth/nonce` → Credential Manager (nonce'lu ID token) → `/v1/auth/google` (Play Integrity). */
export async function signInWithGoogle(): Promise<Tokens> {
  if (!config.googleWebClientId) {
    // `EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID` derlemeye gömülmemiş: genel hata yerine "yapılandırılmamış" gösterilir.
    throw Object.assign(new Error('Google Web client ID yok'), {
      code: GoogleCredentialErrors.unavailable,
    });
  }
  const { nonce } = await request<NonceResponse>('/v1/auth/nonce', { method: 'POST' });
  const idToken = await signInWithGoogleAsync(config.googleWebClientId, nonce);
  const deviceSignal = getAndroidId() ?? undefined;
  const body: GoogleSignInBody = {
    idToken,
    adultConfirmed: true,
    termsVersion: TERMS_VERSION,
    deviceSignal,
  };
  const response = await request<TokenResponse>('/v1/auth/google', {
    method: 'POST',
    body,
    integrity: true,
  });
  return saveTokens(response);
}

/** 18 altı: sunucu tarafı kilit (cihaz). Gövde boş, Play Integrity korumalı. */
export async function reportAgeGateDenied(): Promise<void> {
  await request<void>('/v1/auth/age-gate/deny', { method: 'POST', integrity: true });
}

let refreshing: Promise<Tokens> | null = null;

/**
 * Dönen refresh (ADR-014). Aynı anda tek yenileme (eşzamanlı ikinci kullanım aile iptali tetiklerdi).
 * Sunucu 401 dönerse oturum biter.
 */
export function refreshTokens(): Promise<Tokens> {
  refreshing ??= (async () => {
    try {
      const current = await loadTokens();
      if (!current) {
        throw new SessionExpiredError();
      }
      const response = await request<TokenResponse>('/v1/auth/refresh', {
        method: 'POST',
        body: { refreshToken: current.refreshToken },
      });
      return await saveTokens(response);
    } catch (error) {
      if (error instanceof ApiError && (error.status === 401 || error.status === 400)) {
        await clearTokens();
        throw new SessionExpiredError();
      }
      throw error;
    } finally {
      refreshing = null;
    }
  })();
  return refreshing;
}

async function freshAccessToken(): Promise<string> {
  const tokens = await loadTokens();
  if (!tokens) {
    throw new SessionExpiredError();
  }
  return isAccessFresh(tokens) ? tokens.accessToken : (await refreshTokens()).accessToken;
}

/** Girişli istek: süresi yakınsa önce yeniler; 401'de bir kez yenileyip tekrar dener. */
export async function authorizedRequest<T>(
  path: string,
  options: Omit<Parameters<typeof request>[1], 'accessToken'> = {},
): Promise<T> {
  const accessToken = await freshAccessToken();
  try {
    return await request<T>(path, { ...options, accessToken });
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      const renewed = await refreshTokens();
      return request<T>(path, { ...options, accessToken: renewed.accessToken });
    }
    throw error;
  }
}

export function fetchMe(): Promise<MeResponse> {
  return authorizedRequest<MeResponse>('/v1/me');
}

/**
 * Hesap silme talebi (§8, ADR-047, ADR-051): sunucu tüm oturumları kapatır, kalıcı silme 30 gün içinde yapılır.
 * Yerel çıkış yalnızca talep sunucuya ulaşınca yapılır; başarısızsa hata fırlatılır ve oturum açık kalır.
 */
export async function requestAccountDeletion(): Promise<void> {
  await authorizedRequest<void>('/v1/me', { method: 'DELETE' });
  await clearTokens();
  await clearGoogleCredentialStateAsync();
}

/** Sunucuda oturumu kapatmayı dener; ağ hatası çıkışı engellemez. */
export async function signOut(): Promise<void> {
  try {
    const tokens = await loadTokens();
    if (tokens && isAccessFresh(tokens)) {
      await request<void>('/v1/auth/logout', { method: 'POST', accessToken: tokens.accessToken });
    }
  } catch {
    // Yerel çıkış her koşulda tamamlanır.
  }
  await clearTokens();
  await clearGoogleCredentialStateAsync();
}
