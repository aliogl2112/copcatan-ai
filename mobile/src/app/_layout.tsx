import {
  PlusJakartaSans_400Regular,
  PlusJakartaSans_500Medium,
  PlusJakartaSans_600SemiBold,
  PlusJakartaSans_700Bold,
  PlusJakartaSans_800ExtraBold,
  useFonts,
} from '@expo-google-fonts/plus-jakarta-sans';
import { QueryClient, QueryClientProvider, useQueryClient } from '@tanstack/react-query';
import { Stack } from 'expo-router';
import * as SplashScreen from 'expo-splash-screen';
import * as SystemUI from 'expo-system-ui';
import { StatusBar } from 'expo-status-bar';
import { useEffect, useState } from 'react';
import { I18nextProvider, useTranslation } from 'react-i18next';

import { addPurchasesUpdatedListener } from '../../modules/billing';
import {
  setOverlayDetectMessageLanguage,
  setOverlayLanguage,
  setOverlayTheme,
} from '../../modules/overlay';

import { warmUpIntegrity } from '../auth/integrity';
import { creditsQueryKey } from '../billing/billingApi';
import { completePurchases } from '../billing/purchase';
import { useSession } from '../auth/session';
import { i18n } from '../i18n';
import { useOverlayCreditsBridge } from '../overlay/creditsBridge';
import { syncConsents } from '../overlay/consent';
import { initOverlaySession } from '../overlay/overlaySession';
import { readDetectMessageLanguage, syncPreferences } from '../preferences/preferences';
import { ThemeProvider, useTheme, useThemeContext } from '../theme/ThemeProvider';

void SplashScreen.preventAutoHideAsync();

/**
 * Dil/tema değişince native overlay anında güncellenir; açık panel yeniden çizilir (§10, §13). Ağ isteği yok.
 */
function useOverlayPreferenceBridge() {
  const { i18n } = useTranslation();
  const { preference } = useThemeContext();
  useEffect(() => setOverlayLanguage(i18n.language), [i18n.language]);
  useEffect(() => setOverlayTheme(preference), [preference]);
  useEffect(() => setOverlayDetectMessageLanguage(readDetectMessageLanguage()), []);
}

/**
 * Girişli açılışta yarım kalmış (consume edilmemiş) Play satın alımları sunucuya tamamlatılır (ödeme sonrası ağ koptuysa)
 * ve akış dışı satın alma güncellemeleri (bekleyen ödeme tamamlandı) dinlenir. Bakiye her zaman sunucudan okunur.
 */
function usePurchaseSync(signedIn: boolean) {
  const queryClient = useQueryClient();
  useEffect(() => {
    if (!signedIn) return undefined;
    const refresh = (changed: boolean) => {
      if (changed) void queryClient.invalidateQueries({ queryKey: creditsQueryKey });
    };
    void completePurchases().then(refresh);
    const sub = addPurchasesUpdatedListener(
      (result) => void completePurchases(result.purchases).then(refresh),
    );
    return () => sub.remove();
  }, [signedIn, queryClient]);
}

function RootStack() {
  const theme = useTheme();
  const status = useSession((s) => s.status);
  const bootstrap = useSession((s) => s.bootstrap);
  const [fontsLoaded, fontError] = useFonts({
    PlusJakartaSans_400Regular,
    PlusJakartaSans_500Medium,
    PlusJakartaSans_600SemiBold,
    PlusJakartaSans_700Bold,
    PlusJakartaSans_800ExtraBold,
  });
  const ready = (fontsLoaded || fontError !== null) && status !== 'booting';
  useOverlayPreferenceBridge();
  usePurchaseSync(status === 'signedIn');
  useOverlayCreditsBridge(status === 'signedIn');

  useEffect(() => {
    warmUpIntegrity();
    initOverlaySession();
    bootstrap().catch(() => useSession.setState({ status: 'ageGate' }));
  }, [bootstrap]);

  useEffect(() => {
    // Kök pencere zemini temayla aynı: geçişlerde ve klavyede beyaz parlama olmaz.
    void SystemUI.setBackgroundColorAsync(theme.colors.background);
  }, [theme.colors.background]);

  useEffect(() => {
    // Bekleyen tercih yazımı (önceki oturumda ağ yoksa) girişli açılışta tamamlanır.
    if (status === 'signedIn') {
      void syncPreferences();
      void syncConsents();
    }
  }, [status]);

  useEffect(() => {
    if (ready) {
      void SplashScreen.hideAsync();
    }
  }, [ready]);

  if (!ready) {
    // Splash statiktir (§10); hazır olana kadar native splash görünür kalır.
    return null;
  }

  return (
    <>
      <StatusBar style={theme.scheme === 'dark' ? 'light' : 'dark'} />
      <Stack
        screenOptions={{
          headerShown: false,
          contentStyle: { backgroundColor: theme.colors.background },
        }}
      >
        <Stack.Protected guard={status === 'signedIn'}>
          <Stack.Screen name="index" />
          <Stack.Screen name="settings" />
          <Stack.Screen name="capture-consent" />
          <Stack.Screen name="store" />
          <Stack.Screen name="credit-history" />
          <Stack.Screen name="privacy" />
          <Stack.Screen name="tour" options={{ gestureEnabled: false, animation: 'fade' }} />
        </Stack.Protected>
        <Stack.Protected guard={status === 'signedOut'}>
          <Stack.Screen name="sign-in" />
        </Stack.Protected>
        <Stack.Protected guard={status === 'ageGate'}>
          <Stack.Screen name="age-gate" />
        </Stack.Protected>
        <Stack.Protected guard={status === 'ageLocked'}>
          <Stack.Screen name="age-locked" />
        </Stack.Protected>
      </Stack>
    </>
  );
}

export default function RootLayout() {
  const [queryClient] = useState(
    () => new QueryClient({ defaultOptions: { queries: { retry: 1, staleTime: 60_000 } } }),
  );
  return (
    <I18nextProvider i18n={i18n}>
      <ThemeProvider>
        <QueryClientProvider client={queryClient}>
          <RootStack />
        </QueryClientProvider>
      </ThemeProvider>
    </I18nextProvider>
  );
}
