/* eslint-disable @typescript-eslint/no-require-imports */
// Native modüllerin bellek içi sahteleri. Testler gerçek Keystore/MMKV/Play Integrity'ye dokunmaz.

jest.mock('react-native-mmkv', () => {
  const stores = new Map<string, Map<string, string>>();
  return {
    createMMKV: ({ id }: { id: string }) => {
      const data = stores.get(id) ?? new Map<string, string>();
      stores.set(id, data);
      return {
        getString: (key: string) => data.get(key),
        set: (key: string, value: string) => void data.set(key, value),
        remove: (key: string) => data.delete(key),
        clearAll: () => data.clear(),
      };
    },
  };
});

jest.mock('expo-secure-store', () => {
  const data = new Map<string, string>();
  return {
    __data: data,
    getItemAsync: jest.fn(async (key: string) => data.get(key) ?? null),
    setItemAsync: jest.fn(async (key: string, value: string) => void data.set(key, value)),
    deleteItemAsync: jest.fn(async (key: string) => void data.delete(key)),
  };
});

jest.mock('expo-crypto', () => {
  const crypto = require('node:crypto') as typeof import('node:crypto');
  return {
    CryptoDigestAlgorithm: { SHA256: 'SHA-256' },
    CryptoEncoding: { BASE64: 'base64', HEX: 'hex' },
    digestStringAsync: jest.fn(async (_alg: string, data: string, opts?: { encoding?: string }) =>
      crypto
        .createHash('sha256')
        .update(data, 'utf8')
        .digest(opts?.encoding === 'base64' ? 'base64' : 'hex'),
    ),
    getRandomBytes: jest.fn((n: number) => new Uint8Array(crypto.randomBytes(n))),
  };
});

jest.mock('@expo/app-integrity', () => ({
  prepareIntegrityTokenProviderAsync: jest.fn(async () => undefined),
  requestIntegrityCheckAsync: jest.fn(async (hash: string) => `integrity-token-for:${hash}`),
}));

jest.mock('expo-localization', () => ({
  getLocales: jest.fn(() => [{ languageCode: 'tr', languageTag: 'tr-TR' }]),
}));

jest.mock('./modules/google-credential', () => ({
  GoogleCredentialErrors: {
    canceled: 'ERR_GOOGLE_CANCELED',
    noCredential: 'ERR_GOOGLE_NO_CREDENTIAL',
    unavailable: 'ERR_GOOGLE_UNAVAILABLE',
    failed: 'ERR_GOOGLE_SIGN_IN',
  },
  isGoogleCredentialAvailable: () => true,
  signInWithGoogleAsync: jest.fn(async () => 'google-id-token'),
  clearGoogleCredentialStateAsync: jest.fn(async () => undefined),
}));

// Test yapılandırması: Play Integrity açık, sahte proje numarası.
process.env.EXPO_PUBLIC_API_BASE_URL = 'https://api.test';
process.env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID = 'web-client.apps.googleusercontent.com';
process.env.EXPO_PUBLIC_PLAY_CLOUD_PROJECT_NUMBER = '123456789';

// Reanimated 4 + Worklets: jest'te native çalışma zamanı yok; paketin kendi mock'u bu sürümde
// JSReanimated başlatırken kırıldığı için Skeleton'ın kullandığı yüzey burada taklit edilir.
jest.mock('react-native-worklets', () => ({}));
jest.mock('react-native-reanimated', () => {
  const { View } = require('react-native') as typeof import('react-native');
  return {
    __esModule: true,
    default: { View },
    useSharedValue: (value: number) => ({ value }),
    useAnimatedStyle: (factory: () => object) => factory(),
    useReducedMotion: jest.fn(() => false),
    withRepeat: (animation: unknown) => animation,
    withTiming: (toValue: unknown) => toValue,
    cancelAnimation: () => undefined,
    interpolateColor: (_v: number, _input: number[], output: string[]) => output[0],
  };
});
