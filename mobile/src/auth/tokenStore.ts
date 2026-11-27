import { setOverlayAccessToken } from '../../modules/overlay';
import type { TokenResponse } from '../api/types';
import { secure, secureKeys } from '../storage/secure';

export type Tokens = { accessToken: string; accessExpiresAt: number; refreshToken: string };

/**
 * Token'lar Keystore destekli depoda (§7, ADR-024). Bellekte bir kopya tutulur, her istekte diske gidilmez.
 */
let memory: Tokens | null = null;

export async function saveTokens(
  response: TokenResponse,
  now: number = Date.now(),
): Promise<Tokens> {
  const tokens: Tokens = {
    accessToken: response.accessToken,
    accessExpiresAt: now + response.expiresIn * 1000,
    refreshToken: response.refreshToken,
  };
  await secure.set(secureKeys.refreshToken, tokens.refreshToken);
  await secure.set(secureKeys.accessToken, tokens.accessToken);
  await secure.set(secureKeys.accessTokenExpiresAt, String(tokens.accessExpiresAt));
  memory = tokens;
  // Overlay yalnızca kısa ömürlü access token'ı bellekte tutar; refresh token köprüden geçmez (ADR-030).
  setOverlayAccessToken(tokens.accessToken, tokens.accessExpiresAt);
  return tokens;
}

export async function loadTokens(): Promise<Tokens | null> {
  if (memory) {
    return memory;
  }
  const refreshToken = await secure.get(secureKeys.refreshToken);
  if (!refreshToken) {
    return null;
  }
  const accessToken = (await secure.get(secureKeys.accessToken)) ?? '';
  const accessExpiresAt = Number((await secure.get(secureKeys.accessTokenExpiresAt)) ?? '0') || 0;
  memory = { accessToken, accessExpiresAt, refreshToken };
  setOverlayAccessToken(accessToken || null, accessExpiresAt);
  return memory;
}

export async function clearTokens(): Promise<void> {
  memory = null;
  setOverlayAccessToken(null, 0);
  await secure.remove(secureKeys.refreshToken);
  await secure.remove(secureKeys.accessToken);
  await secure.remove(secureKeys.accessTokenExpiresAt);
}

/** Bitişe 30 sn kala yenilenir (saat kayması payı). */
export const ACCESS_REFRESH_MARGIN_MS = 30_000;

export function isAccessFresh(tokens: Tokens, now: number = Date.now()): boolean {
  return tokens.accessToken.length > 0 && tokens.accessExpiresAt - ACCESS_REFRESH_MARGIN_MS > now;
}

/** Yalnızca testler için. */
export function resetTokenMemory(): void {
  memory = null;
}
