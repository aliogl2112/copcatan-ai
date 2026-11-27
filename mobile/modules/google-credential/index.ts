import { requireOptionalNativeModule } from 'expo';

/**
 * Android Credential Manager + Google Identity Services (§7; eski GoogleSignIn API'si yok). Yerel Expo
 * modülü, ADR-025. ID token yalnızca sunucuya gönderilir; loglanmaz, saklanmaz.
 */
type GoogleCredentialNative = {
  signInAsync(serverClientId: string, nonce: string): Promise<string>;
  clearStateAsync(): Promise<void>;
};

const native = requireOptionalNativeModule<GoogleCredentialNative>('GoogleCredential');

/** Native hata kodları (Kotlin `CodedException`). */
export const GoogleCredentialErrors = {
  canceled: 'ERR_GOOGLE_CANCELED',
  noCredential: 'ERR_GOOGLE_NO_CREDENTIAL',
  unavailable: 'ERR_GOOGLE_UNAVAILABLE',
  failed: 'ERR_GOOGLE_SIGN_IN',
} as const;

export function isGoogleCredentialAvailable(): boolean {
  return native !== null;
}

export async function signInWithGoogleAsync(
  serverClientId: string,
  nonce: string,
): Promise<string> {
  if (!native) {
    throw Object.assign(new Error('GoogleCredential native modülü yok'), {
      code: GoogleCredentialErrors.unavailable,
    });
  }
  return native.signInAsync(serverClientId, nonce);
}

export async function clearGoogleCredentialStateAsync(): Promise<void> {
  await native?.clearStateAsync();
}
