import { authorizedRequest } from '../auth/authApi';
import { kv, prefKeys } from '../storage/kv';

/**
 * Ekran okuma için "prominent disclosure" ve KVKK açık rızası (§3, §8, §11, ADR-048). Metin değişirse sürüm artırılır
 * ve rıza yeniden istenir; sürüm sunucudaki `Consent:RequiredVersion` ile aynı olmalı. Onay yerelde hemen geçerli
 * olur ve `POST /v1/me/consents` ile sunucuya yazılır (öneri uçları sunucudaki kaydı ister). Ağ yoksa "bekliyor"
 * işareti kalır, girişli açılışta tekrar denenir.
 */
export const CAPTURE_CONSENT_VERSION = 'capture-2026-11';

/** Öneri için gerekli rızalar: ekran yakalama, yapay zekâ işleme, yurt dışı sağlayıcıya aktarım. */
export const CONSENT_TYPES = ['screen_capture', 'ai_processing', 'cross_border_transfer'] as const;

export function hasCaptureConsent(): boolean {
  return kv.getString(prefKeys.captureConsentVersion) === CAPTURE_CONSENT_VERSION;
}

export function acceptCaptureConsent(): Promise<void> {
  kv.setString(prefKeys.captureConsentVersion, CAPTURE_CONSENT_VERSION);
  kv.setString(prefKeys.consentSyncPending, '1');
  return syncConsents();
}

export function isConsentSyncPending(): boolean {
  return kv.getString(prefKeys.consentSyncPending) === '1';
}

let syncing: Promise<void> | null = null;

/** Bekleyen rıza varsa sunucuya yazar; hata yutulur (en iyi çaba, sonraki açılışta tekrar). */
export function syncConsents(): Promise<void> {
  if (!isConsentSyncPending() || !hasCaptureConsent()) {
    return Promise.resolve();
  }
  syncing ??= (async () => {
    try {
      await authorizedRequest('/v1/me/consents', {
        method: 'POST',
        body: { version: CAPTURE_CONSENT_VERSION, types: CONSENT_TYPES },
      });
      kv.remove(prefKeys.consentSyncPending);
    } catch {
      // Ağ/oturum hatası: işaret kalır.
    } finally {
      syncing = null;
    }
  })();
  return syncing;
}

export type ConsentType = (typeof CONSENT_TYPES)[number];

export type ConsentRecord = { type: ConsentType; version: string; grantedAt: string };

/** `GET /v1/me/consents`: sunucudaki etkin rızalar; `complete` öneri uçlarının kapısıyla aynıdır. */
export type ConsentsStatus = {
  requiredVersion: string;
  complete: boolean;
  consents: ConsentRecord[];
};

export const consentsQueryKey = ['consents'] as const;

export function fetchConsents(): Promise<ConsentsStatus> {
  return authorizedRequest<ConsentsStatus>('/v1/me/consents');
}

/**
 * Rızayı geri çeker (`DELETE /v1/me/consents/{tür}`, ADR-048). Sunucu yanıt verdikten sonra yerel onay da
 * silinir: Başlat yeniden açıklama ekranını gösterir, onaylanınca üç rıza birlikte yeniden yazılır. Geri çekme
 * sunucuya ulaşamazsa hata fırlatır ve yerel durum değişmez (kapı sunucuda olduğu için yerel silme tek başına
 * rızayı geri çekmiş sayılmaz).
 */
export async function withdrawConsent(type: ConsentType): Promise<void> {
  await authorizedRequest<void>(`/v1/me/consents/${type}`, { method: 'DELETE' });
  kv.remove(prefKeys.captureConsentVersion);
  kv.remove(prefKeys.consentSyncPending);
}
