import * as AppIntegrity from '@expo/app-integrity';
import { CryptoDigestAlgorithm, CryptoEncoding, digestStringAsync } from 'expo-crypto';

import { config } from '../config';
import { base64ToBase64Url } from './encoding';

/**
 * Play Integrity standard request (§8, ADR-016). İstek özeti backend ile birebir aynı:
 * `base64url(SHA-256("{METHOD}\n{path}\n{deviceId}\n" + gövde))`. Gövde, gönderilen JSON dizgesinin ta kendisi.
 */
export async function computeRequestHash(
  method: string,
  path: string,
  deviceId: string,
  body: string,
): Promise<string> {
  const digest = await digestStringAsync(
    CryptoDigestAlgorithm.SHA256,
    `${method.toUpperCase()}\n${path}\n${deviceId}\n${body}`,
    { encoding: CryptoEncoding.BASE64 },
  );
  return base64ToBase64Url(digest);
}

export class IntegrityUnavailableError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'IntegrityUnavailableError';
  }
}

const PROVIDER_INVALID = 'ERR_APP_INTEGRITY_PROVIDER_INVALID';

let prepared: Promise<void> | null = null;

function prepare(): Promise<void> {
  if (!config.playCloudProjectNumber) {
    return Promise.reject(new IntegrityUnavailableError('Play Integrity yapılandırılmamış'));
  }
  prepared ??= AppIntegrity.prepareIntegrityTokenProviderAsync(config.playCloudProjectNumber).catch(
    (error: unknown) => {
      prepared = null;
      throw error;
    },
  );
  return prepared;
}

function errorCode(error: unknown): string | undefined {
  return typeof error === 'object' && error !== null && 'code' in error
    ? String((error as { code: unknown }).code)
    : undefined;
}

/**
 * `X-Play-Integrity` değeri. Yerel geliştirmede (`integrityDisabled`) `null` döner ve başlık gönderilmez.
 * Sağlayıcının süresi dolduysa bir kez yeniden hazırlanır.
 */
export async function getIntegrityToken(requestHash: string): Promise<string | null> {
  if (config.integrityDisabled) {
    return null;
  }
  await prepare();
  try {
    return await AppIntegrity.requestIntegrityCheckAsync(requestHash);
  } catch (error) {
    if (errorCode(error) !== PROVIDER_INVALID) {
      throw error;
    }
    prepared = null;
    await prepare();
    return AppIntegrity.requestIntegrityCheckAsync(requestHash);
  }
}

/** Uygulama açılışında arka planda ısıtma; hata yutulur, ilk korumalı istekte tekrar denenir. */
export function warmUpIntegrity(): void {
  if (!config.integrityDisabled && config.playCloudProjectNumber) {
    prepare().catch(() => undefined);
  }
}

/** Yalnızca testler için. */
export function resetIntegrityProvider(): void {
  prepared = null;
}
