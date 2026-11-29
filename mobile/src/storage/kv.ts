import { createMMKV } from 'react-native-mmkv';

/**
 * Hassas olmayan tercihler (dil, tema). MMKV senkron okunduğu için açılışta titreme olmaz (§10).
 * Token, cihaz kimliği ve yaş kilidi burada TUTULMAZ; onlar `secure.ts` (Keystore) içindedir (ADR-024).
 */
const storage = createMMKV({ id: 'copcatan.prefs' });

export const prefKeys = {
  language: 'pref.language',
  themePreference: 'pref.theme',
  detectMessageLanguage: 'pref.detectMessageLanguage',
  /** '1' ise tercihler sunucuya henüz yazılmadı (`PATCH /v1/me/preferences`, ADR-030). */
  preferencesSyncPending: 'pref.syncPending',
  /** Kabul edilen ekran okuma rıza metni sürümü (§3 prominent disclosure). */
  captureConsentVersion: 'pref.captureConsent',
  /** Rıza sunucuya henüz yazılamadı (ADR-048). */
  consentSyncPending: 'pref.consentSyncPending',
  /** '1' ise ilk açılış öğreticisi bitirildi veya atlandı (§9); sunucuda da `tourCompleted` tutulur. */
  tourCompleted: 'pref.tourCompleted',
} as const;

export type PrefKey = (typeof prefKeys)[keyof typeof prefKeys];

export const kv = {
  getString(key: PrefKey): string | undefined {
    return storage.getString(key);
  },
  setString(key: PrefKey, value: string): void {
    storage.set(key, value);
  },
  remove(key: PrefKey): void {
    storage.remove(key);
  },
};
