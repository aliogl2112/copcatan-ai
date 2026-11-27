import { kv, prefKeys } from '../storage/kv';

/**
 * Ekran okuma için "prominent disclosure" rızası (§3, §11). Metin değişirse sürüm artırılır ve rıza yeniden
 * istenir. Sunucudaki `ConsentRecords` kaydı KVKK rıza işiyle gelir (PROGRESS Sıradaki); o zamana kadar yerel.
 */
export const CAPTURE_CONSENT_VERSION = 'capture-2026-11';

export function hasCaptureConsent(): boolean {
  return kv.getString(prefKeys.captureConsentVersion) === CAPTURE_CONSENT_VERSION;
}

export function acceptCaptureConsent(): void {
  kv.setString(prefKeys.captureConsentVersion, CAPTURE_CONSENT_VERSION);
}
