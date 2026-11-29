import { setOverlayDetectMessageLanguage } from '../../modules/overlay';
import { authorizedRequest } from '../auth/authApi';
import { isLanguage } from '../i18n';
import { kv, prefKeys } from '../storage/kv';

/**
 * Tercihler istemcide MMKV'dedir; sunucuya yalnızca tercih olarak yazılır (§10, ADR-030). Değişiklik anında ağ
 * isteği yapılmaz (§13): değişiklik "bekliyor" işaretlenir, Ayarlar'dan çıkınca veya girişli açılışta
 * `PATCH /v1/me/preferences` ile gönderilir. Başarısızsa işaret kalır, sonra tekrar denenir.
 */
export type PreferencesBody = {
  language?: string;
  theme?: string;
  detectMessageLanguage: boolean;
  /** Tek yönlü (§9): yalnızca `true` gönderilir, sunucu `false`u reddeder. */
  tourCompleted?: true;
};

export function readDetectMessageLanguage(): boolean {
  return kv.getString(prefKeys.detectMessageLanguage) === '1';
}

export function writeDetectMessageLanguage(enabled: boolean): void {
  kv.setString(prefKeys.detectMessageLanguage, enabled ? '1' : '0');
  setOverlayDetectMessageLanguage(enabled);
  markPreferencesDirty();
}

export function markPreferencesDirty(): void {
  kv.setString(prefKeys.preferencesSyncPending, '1');
}

export function isPreferencesSyncPending(): boolean {
  return kv.getString(prefKeys.preferencesSyncPending) === '1';
}

export function currentPreferences(): PreferencesBody {
  const language = kv.getString(prefKeys.language);
  const theme = kv.getString(prefKeys.themePreference);
  return {
    ...(isLanguage(language) ? { language } : {}),
    ...(theme === 'system' || theme === 'light' || theme === 'dark' ? { theme } : {}),
    detectMessageLanguage: readDetectMessageLanguage(),
    ...(kv.getString(prefKeys.tourCompleted) === '1' ? { tourCompleted: true as const } : {}),
  };
}

let syncing: Promise<void> | null = null;

/** Bekleyen tercih varsa sunucuya yazar; hata yutulur (en iyi çaba). */
export function syncPreferences(): Promise<void> {
  if (!isPreferencesSyncPending()) {
    return Promise.resolve();
  }
  syncing ??= (async () => {
    try {
      await authorizedRequest('/v1/me/preferences', {
        method: 'PATCH',
        body: currentPreferences(),
      });
      kv.remove(prefKeys.preferencesSyncPending);
    } catch {
      // Ağ/oturum hatası: işaret kalır, sonraki fırsatta tekrar denenir.
    } finally {
      syncing = null;
    }
  })();
  return syncing;
}
