// Yayın derlemesi yapılandırma kapısı (ADR-059, docs/ucretli-kurulum.md). Expo config plugin: COPCATAN_RELEASE=1 ile
// prebuild/derleme sırasında zorunlu EXPO_PUBLIC_* değerleri ve sertifika pinleri yoksa derleme net hatayla durur.
// Yerel/debug derlemeyi etkilemez (bayrak yoksa hiçbir şey yapmaz). Bu değerler sır değildir.
const { resolvePinning } = require('./networkSecurity');

const LOCAL_HOSTS = ['localhost', '127.0.0.1', '10.0.2.2'];

/** Eksik/geçersiz yayın ayarlarını döndürür (boş dizi = tamam). */
function releaseConfigErrors(env) {
  const errors = [];
  const api = env.EXPO_PUBLIC_API_BASE_URL ?? '';
  let url = null;
  try {
    url = api ? new URL(api) : null;
  } catch {
    url = null;
  }
  if (!url || url.protocol !== 'https:' || LOCAL_HOSTS.includes(url.hostname)) {
    errors.push('EXPO_PUBLIC_API_BASE_URL: https üretim API adresi gerekli.');
  }
  if (!/\.apps\.googleusercontent\.com$/.test(env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID ?? '')) {
    errors.push('EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID: Google Web client ID gerekli.');
  }
  if (!/^\d{6,20}$/.test(env.EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER ?? '')) {
    errors.push(
      'EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER: Google Cloud proje numarası (rakam) gerekli.',
    );
  }
  if (!/^[A-Za-z0-9_-]{40,}$/.test(env.EXPO_PUBLIC_ENVELOPE_SIGNING_KEY ?? '')) {
    errors.push(
      'EXPO_PUBLIC_ENVELOPE_SIGNING_KEY: zarf imza genel anahtarı (SPKI, base64url) gerekli.',
    );
  }
  if (env.EXPO_PUBLIC_PLAY_INTEGRITY === 'disabled') {
    errors.push('EXPO_PUBLIC_PLAY_INTEGRITY=disabled yayında kullanılamaz.');
  }
  if (env.EXPO_PUBLIC_SUGGESTION_SOURCE && env.EXPO_PUBLIC_SUGGESTION_SOURCE !== 'remote') {
    errors.push('EXPO_PUBLIC_SUGGESTION_SOURCE yayında boş ya da "remote" olmalı.');
  }
  try {
    if (resolvePinning(env).pins.length === 0) {
      errors.push(
        'COPCATAN_API_PINS ve COPCATAN_PIN_EXPIRATION: en az 2 SPKI pini gerekli (ADR-044).',
      );
    }
  } catch (error) {
    errors.push(error instanceof Error ? error.message : String(error));
  }
  return errors;
}

function withReleaseConfig(config) {
  if (process.env.COPCATAN_RELEASE !== '1') return config;
  const errors = releaseConfigErrors(process.env);
  if (errors.length > 0) {
    throw new Error(
      `COPCATAN_RELEASE=1 ama yayın ayarları eksik (docs/ucretli-kurulum.md):\n- ${errors.join('\n- ')}`,
    );
  }
  return config;
}

module.exports = withReleaseConfig;
module.exports.releaseConfigErrors = releaseConfigErrors;
