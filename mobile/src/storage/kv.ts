import { createMMKV } from 'react-native-mmkv';

/**
 * Hassas olmayan tercihler (dil, tema). MMKV senkron okunduğu için açılışta titreme olmaz (§10).
 * Token, cihaz kimliği ve yaş kilidi burada TUTULMAZ; onlar `secure.ts` (Keystore) içindedir (ADR-024).
 */
const storage = createMMKV({ id: 'copcatan.prefs' });

export const prefKeys = {
  language: 'pref.language',
  themePreference: 'pref.theme',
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
