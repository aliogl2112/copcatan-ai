/**
 * Derleme zamanı yapılandırması (`EXPO_PUBLIC_*`, `.env.example`). Bunlar sır değildir: API adresi,
 * Google Web client ID'si ve Play Integrity bulut proje numarası APK'dan zaten okunabilir.
 * Sır, anahtar, token burada YOK (CLAUDE.md §3).
 */
export type AppConfig = {
  apiBaseUrl: string;
  googleWebClientId: string;
  playCloudProjectNumber: string;
  /** Yalnızca yerel geliştirme: backend `PlayIntegrity:Mode=Disabled` iken başlık gönderilmez. */
  integrityDisabled: boolean;
  /**
   * Zarf anahtarı imzasını doğrulayan sabit ES256 genel anahtarı (SPKI, base64url; sır değil). Release'te yoksa
   * öneri üretilmez (ADR-053).
   */
  envelopeSigningKey: string;
  /** Overlay gerçek API'yi kullanır: release'te her zaman, debug'da yalnızca `EXPO_PUBLIC_SUGGESTION_SOURCE=remote`. */
  remoteSuggestions: boolean;
};

/** Kullanım koşulları sürümü; backend `TermsVersion` biçimi `[A-Za-z0-9._-]{1,32}`. */
export const TERMS_VERSION = '2026-11-27';

type Env = Record<string, string | undefined>;

/** Expo yalnızca statik `process.env.EXPO_PUBLIC_X` erişimini derlemede gömer; bu yüzden tek tek okunur. */
function bundledEnv(): Env {
  return {
    EXPO_PUBLIC_API_BASE_URL: process.env.EXPO_PUBLIC_API_BASE_URL,
    EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID: process.env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID,
    EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER: process.env.EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER,
    EXPO_PUBLIC_PLAY_INTEGRITY: process.env.EXPO_PUBLIC_PLAY_INTEGRITY,
    EXPO_PUBLIC_ENVELOPE_SIGNING_KEY: process.env.EXPO_PUBLIC_ENVELOPE_SIGNING_KEY,
    EXPO_PUBLIC_SUGGESTION_SOURCE: process.env.EXPO_PUBLIC_SUGGESTION_SOURCE,
  };
}

export function readConfig(env: Env = bundledEnv()): AppConfig {
  return {
    apiBaseUrl: (env.EXPO_PUBLIC_API_BASE_URL ?? '').replace(/\/+$/, ''),
    googleWebClientId: env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID ?? '',
    playCloudProjectNumber: env.EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER ?? '',
    integrityDisabled: __DEV__ && env.EXPO_PUBLIC_PLAY_INTEGRITY === 'disabled',
    envelopeSigningKey: env.EXPO_PUBLIC_ENVELOPE_SIGNING_KEY ?? '',
    remoteSuggestions: !__DEV__ || env.EXPO_PUBLIC_SUGGESTION_SOURCE === 'remote',
  };
}

export const config = readConfig();
