#!/usr/bin/env node
// Release manifest izin denetimi (§11 izin minimumu, ADR-031). Önce: cd android && ./gradlew :app:processReleaseMainManifest
// Yalnızca ihlalleri yazar; çıkış kodu 1 = ihlal.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const file =
  process.argv[2] ??
  join(
    root,
    'android/app/build/intermediates/merged_manifest/release/processReleaseMainManifest/AndroidManifest.xml',
  );

/** Yayında bulunmaması gereken izinler (debug'da Metro için gelen ACCESS_LOCAL_NETWORK dahil). */
export const FORBIDDEN = [
  /^android\.permission\.ACCESS_LOCAL_NETWORK$/,
  /^android\.permission\.ACCESS_(FINE|COARSE|BACKGROUND)_LOCATION$/,
  /^android\.permission\.NEARBY_WIFI_DEVICES$/,
  /^android\.permission\.BLUETOOTH/,
  /^android\.permission\.QUERY_ALL_PACKAGES$/,
  /^android\.permission\.READ_MEDIA_/,
  /^android\.permission\.(READ|WRITE)_EXTERNAL_STORAGE$/,
  /^android\.permission\.BIND_ACCESSIBILITY_SERVICE$/,
  /^android\.permission\.RECORD_AUDIO$/,
  /^android\.permission\.CAMERA$/,
  /^android\.permission\.SYSTEM_ALERT_WINDOW_DEBUG$/,
];

export const REQUIRED = [
  'android.permission.SYSTEM_ALERT_WINDOW',
  'android.permission.FOREGROUND_SERVICE_MEDIA_PROJECTION',
  'android.permission.POST_NOTIFICATIONS',
  // Play Billing Library manifesti ekler; abonelik için zorunlu (ADR-036).
  'com.android.vending.BILLING',
];

export function checkManifest(xml) {
  const permissions = [
    ...xml.matchAll(/<uses-permission(?:-sdk-23)?\b[^>]*android:name="([^"]+)"/g),
  ].map((m) => m[1]);
  const problems = [];
  for (const p of permissions) {
    if (FORBIDDEN.some((re) => re.test(p))) problems.push(`yasak izin: ${p}`);
  }
  for (const p of REQUIRED) {
    if (!permissions.includes(p)) problems.push(`eksik izin: ${p}`);
  }
  if (!/foregroundServiceType="mediaProjection"/.test(xml))
    problems.push('mediaProjection servisi yok');
  if (/android\.accessibilityservice|BIND_ACCESSIBILITY_SERVICE/.test(xml))
    problems.push('erişilebilirlik servisi var');
  return problems;
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const problems = checkManifest(readFileSync(file, 'utf8'));
  if (problems.length > 0) {
    for (const p of problems) console.error(p);
    process.exit(1);
  }
  process.stdout.write('Release manifest izinleri uygun.\n');
}
