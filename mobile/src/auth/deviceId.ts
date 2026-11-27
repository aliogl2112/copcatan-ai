import { getRandomBytes } from 'expo-crypto';

import { secure, secureKeys } from '../storage/secure';
import { toBase64Url } from './encoding';

/** Backend `X-Device-Id` biçimi (ADR-014/016). */
export const DEVICE_ID_PATTERN = /^[A-Za-z0-9_-]{16,64}$/;

let cached: string | null = null;

/** İlk açılışta üretilen rastgele kurulum kimliği (32 bayt, base64url = 43 karakter); Keystore'da durur. */
export async function getDeviceId(): Promise<string> {
  if (cached) {
    return cached;
  }
  const stored = await secure.get(secureKeys.deviceId);
  if (stored && DEVICE_ID_PATTERN.test(stored)) {
    cached = stored;
    return stored;
  }
  const created = toBase64Url(getRandomBytes(32));
  await secure.set(secureKeys.deviceId, created);
  cached = created;
  return created;
}

/** Yalnızca testler için. */
export function resetDeviceIdCache(): void {
  cached = null;
}
