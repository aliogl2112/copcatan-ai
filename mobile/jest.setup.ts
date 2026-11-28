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

// Overlay native modülü: durum bellekte; testler `__overlay` ile ayarlar ve çağrıları denetler.
jest.mock('./modules/overlay', () => {
  const state = { canDraw: true, active: false, startResult: 'started' as string };
  const listeners: Record<string, ((event: unknown) => void)[]> = {};
  const add = (name: string) => (listener: (event: unknown) => void) => {
    (listeners[name] ??= []).push(listener);
    return { remove: jest.fn() };
  };
  return {
    __overlay: { state, listeners },
    OverlayErrors: {
      overlayPermission: 'ERR_OVERLAY_PERMISSION',
      unavailable: 'ERR_OVERLAY_UNAVAILABLE',
      busy: 'ERR_OVERLAY_BUSY',
    },
    isOverlayAvailable: jest.fn(() => true),
    canDrawOverlays: jest.fn(() => state.canDraw),
    isSessionActive: jest.fn(() => state.active),
    openOverlaySettings: jest.fn(),
    startSessionAsync: jest.fn(async () => {
      if (state.startResult === 'started') state.active = true;
      return state.startResult;
    }),
    stopSession: jest.fn(() => {
      state.active = false;
    }),
    setOverlayLanguage: jest.fn(),
    setOverlayTheme: jest.fn(),
    setOverlayDetectMessageLanguage: jest.fn(),
    setOverlayAccessToken: jest.fn(),
    setOverlayCreditBalance: jest.fn(),
    addSessionListener: jest.fn(add('onSessionChange')),
    addAccessTokenRequestListener: jest.fn(add('onAccessTokenRequest')),
    addCreditsRequestListener: jest.fn(add('onCreditsRequest')),
    addIntegrityRequestListener: jest.fn(add('onIntegrityRequest')),
    configureOverlayApi: jest.fn(),
    resolveOverlayIntegrity: jest.fn(),
  };
});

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

// Play Billing native modülü: testler `__billing` ile ürün/satın alma sonuçlarını ayarlar.
jest.mock('./modules/billing', () => {
  const state = {
    products: [] as unknown[],
    purchaseResult: { status: 'ok', purchases: [] as unknown[] } as {
      status: string;
      purchases: unknown[];
    },
    unconsumed: [] as unknown[],
    androidId: 'a1b2c3d4e5f60718' as string | null,
  };
  const listeners: ((event: unknown) => void)[] = [];
  return {
    __billing: { state, listeners },
    BillingErrors: {
      unavailable: 'ERR_BILLING_UNAVAILABLE',
      productNotFound: 'ERR_BILLING_PRODUCT_NOT_FOUND',
      busy: 'ERR_BILLING_BUSY',
      network: 'ERR_BILLING_NETWORK',
      failed: 'ERR_BILLING_FAILED',
    },
    isBillingAvailable: jest.fn(() => true),
    getAndroidId: jest.fn(() => state.androidId),
    getProductsAsync: jest.fn(async () => state.products),
    purchaseAsync: jest.fn(async () => state.purchaseResult),
    queryUnconsumedPurchasesAsync: jest.fn(async () => state.unconsumed),
    addPurchasesUpdatedListener: jest.fn((listener: (event: unknown) => void) => {
      listeners.push(listener);
      return { remove: jest.fn() };
    }),
  };
});
