import { getLocales } from 'expo-localization';
import { createInstance } from 'i18next';
import { initReactI18next } from 'react-i18next';

import { kv, prefKeys } from '../storage/kv';
import en from './locales/en.json';
import tr from './locales/tr.json';

/**
 * Metinler uygulamayla paketlenen JSON'dadır; apiden çeviri çekilmez (§10, CLAUDE.md §3).
 * Dil değişimi `changeLanguage` ile anında yeniden çizer; uygulama yeniden başlamaz, ağ isteği yapılmaz.
 */
export const supportedLanguages = ['tr', 'en'] as const;
export type Language = (typeof supportedLanguages)[number];

export const resources = {
  tr: { translation: tr },
  en: { translation: en },
} as const;

export function isLanguage(value: unknown): value is Language {
  return supportedLanguages.some((l) => l === value);
}

/** Cihaz dili `tr` ise Türkçe, değilse İngilizce (§10). */
export function detectDeviceLanguage(): Language {
  const code = getLocales()[0]?.languageCode?.toLowerCase();
  return code === 'tr' ? 'tr' : 'en';
}

export function initialLanguage(): Language {
  const stored = kv.getString(prefKeys.language);
  return isLanguage(stored) ? stored : detectDeviceLanguage();
}

export const i18n = createInstance();

void i18n.use(initReactI18next).init({
  resources,
  lng: initialLanguage(),
  fallbackLng: 'en',
  supportedLngs: [...supportedLanguages],
  interpolation: { escapeValue: false },
  returnNull: false,
  initAsync: false,
});

/** Seçimi MMKV'ye yazar ve açık ekranları yeniden çizer. Sunucuya tercih yazımı F5+ (`PATCH /v1/me/preferences`). */
export async function changeLanguage(language: Language): Promise<void> {
  kv.setString(prefKeys.language, language);
  await i18n.changeLanguage(language);
}

/** Tarih/sayı biçimi `Intl` ile ve aktif dile göre (§10). */
export function formatDate(value: Date | string, language: string): string {
  const date = typeof value === 'string' ? new Date(value) : value;
  return new Intl.DateTimeFormat(language === 'tr' ? 'tr-TR' : 'en-US', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  }).format(date);
}
