import * as SecureStore from 'expo-secure-store';

/**
 * Android Keystore destekli depo (expo-secure-store: Keystore anahtarıyla şifrelenmiş SharedPreferences,
 * yedeğe girmez). Token'lar, kurulum kimliği ve yerel yaş kilidi burada durur (§7, ADR-024).
 * Değerler loglanmaz, JS dışına (sunucu dışında) çıkmaz.
 */
export const secureKeys = {
  deviceId: 'copcatan.device_id',
  refreshToken: 'copcatan.refresh_token',
  accessToken: 'copcatan.access_token',
  accessTokenExpiresAt: 'copcatan.access_expires_at',
  ageGateLock: 'copcatan.age_gate_lock',
  adultConfirmed: 'copcatan.adult_confirmed',
} as const;

export type SecureKey = (typeof secureKeys)[keyof typeof secureKeys];

export const secure = {
  get(key: SecureKey): Promise<string | null> {
    return SecureStore.getItemAsync(key);
  },
  set(key: SecureKey, value: string): Promise<void> {
    return SecureStore.setItemAsync(key, value);
  },
  remove(key: SecureKey): Promise<void> {
    return SecureStore.deleteItemAsync(key);
  },
};
