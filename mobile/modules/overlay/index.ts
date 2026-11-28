import { requireOptionalNativeModule, type EventSubscription } from 'expo';

/**
 * Yüzen baloncuk + ekran okuma oturumu (§3, ADR-027). Köprüden yalnızca izin/oturum durumu ve tercihler geçer;
 * ekran görüntüsü ve öneri metinleri JS'e hiç girmez.
 */
export type SessionEndReason = 'user' | 'system' | 'idle' | 'error';
export type SessionChangeEvent = { active: boolean; reason: SessionEndReason | null };
export type StartResult = 'started' | 'canceled';

type OverlayEvents = {
  onSessionChange: (event: SessionChangeEvent) => void;
  onAccessTokenRequest: () => void;
  onCreditsRequest: () => void;
  onIntegrityRequest: (event: IntegrityRequestEvent) => void;
};

/** Native yalnızca istek özetini ister; görüntü ve gövde köprüye girmez (ADR-053). */
export type IntegrityRequestEvent = { id: string; requestHash: string };

type OverlayNative = {
  canDrawOverlays(): boolean;
  isSessionActive(): boolean;
  openOverlaySettings(): boolean;
  startSessionAsync(): Promise<StartResult>;
  stopSession(): void;
  setLanguage(language: string): void;
  setThemePreference(theme: string): void;
  setDetectMessageLanguage(enabled: boolean): void;
  setAccessToken(token: string | null, expiresAt: number): void;
  setCreditBalance(balance: number | null): void;
  configureApi(baseUrl: string | null, deviceId: string | null, signingKey: string | null): void;
  resolveIntegrity(id: string, token: string | null, ok: boolean): void;
  addListener<E extends keyof OverlayEvents>(
    event: E,
    listener: OverlayEvents[E],
  ): EventSubscription;
};

const native = requireOptionalNativeModule<OverlayNative>('CopcatanOverlay');

/** Native hata kodları (Kotlin `CodedException`). */
export const OverlayErrors = {
  overlayPermission: 'ERR_OVERLAY_PERMISSION',
  unavailable: 'ERR_OVERLAY_UNAVAILABLE',
  busy: 'ERR_OVERLAY_BUSY',
} as const;

export function isOverlayAvailable(): boolean {
  return native !== null;
}

export function canDrawOverlays(): boolean {
  return native?.canDrawOverlays() ?? false;
}

export function isSessionActive(): boolean {
  return native?.isSessionActive() ?? false;
}

export function openOverlaySettings(): void {
  native?.openOverlaySettings();
}

export async function startSessionAsync(): Promise<StartResult> {
  if (!native) {
    throw Object.assign(new Error('Overlay native modülü yok'), {
      code: OverlayErrors.unavailable,
    });
  }
  return native.startSessionAsync();
}

export function stopSession(): void {
  native?.stopSession();
}

export function setOverlayLanguage(language: string): void {
  native?.setLanguage(language);
}

export function setOverlayTheme(theme: string): void {
  native?.setThemePreference(theme);
}

export function setOverlayDetectMessageLanguage(enabled: boolean): void {
  native?.setDetectMessageLanguage(enabled);
}

/** Access token yalnızca native belleğe iter (ADR-030); refresh token köprüden geçmez. */
export function setOverlayAccessToken(token: string | null, expiresAt: number): void {
  native?.setAccessToken(token, expiresAt);
}

/** Panelde gösterilen kalan hak (yalnızca gösterim; harcama kararı sunucuda, §7). null = gösterme. */
export function setOverlayCreditBalance(balance: number | null): void {
  native?.setCreditBalance(balance);
}

/** Overlay panel açılınca ve başarılı üretimden sonra bakiyenin yeniden okunmasını ister. */
export function addCreditsRequestListener(listener: () => void): EventSubscription | null {
  return native?.addListener('onCreditsRequest', listener) ?? null;
}

export function addSessionListener(
  listener: (event: SessionChangeEvent) => void,
): EventSubscription | null {
  return native?.addListener('onSessionChange', listener) ?? null;
}

export function addAccessTokenRequestListener(listener: () => void): EventSubscription | null {
  return native?.addListener('onAccessTokenRequest', listener) ?? null;
}

/** Gerçek öneri istemcisinin ayarı (ADR-053). Sır içermez; null ile kapatılır. */
export function configureOverlayApi(
  baseUrl: string | null,
  deviceId: string | null,
  signingKey: string | null,
): void {
  native?.configureApi(baseUrl, deviceId, signingKey);
}

export function resolveOverlayIntegrity(id: string, token: string | null, ok: boolean): void {
  native?.resolveIntegrity(id, token, ok);
}

export function addIntegrityRequestListener(
  listener: (event: IntegrityRequestEvent) => void,
): EventSubscription | null {
  return native?.addListener('onIntegrityRequest', listener) ?? null;
}
