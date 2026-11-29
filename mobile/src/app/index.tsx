import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useEffect } from 'react';
import { AppState, View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { openOverlaySettings } from '../../modules/overlay';
import { fetchMe, SessionExpiredError } from '../auth/authApi';
import { CreditsCard } from '../billing/CreditsCard';
import { useCredits } from '../billing/useCredits';
import { useSession } from '../auth/session';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { Wordmark } from '../components/Wordmark';
import { formatDate } from '../i18n';
import { useOverlaySession } from '../overlay/overlaySession';
import { useTheme } from '../theme/ThemeProvider';
import { shouldAutoStartTour } from '../tour/tourState';

/** Profil kartı yüklenirken aynı yerleşimde skeleton (§10: giriş sonrası profil). */
function ProfileSkeleton() {
  const theme = useTheme();
  return (
    <SkeletonRegion>
      <View style={{ gap: theme.spacing.sm }}>
        <Skeleton height={theme.typography.heading.lineHeight} width="60%" />
        <Skeleton height={theme.typography.body.lineHeight} width="80%" />
      </View>
    </SkeletonRegion>
  );
}

/** Overlay izni yoksa açıklama + ayar sayfasına yönlendirme (§2: Başlat'ta izinler alınır). */
function OverlayPermissionCard() {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <View
      testID="overlay-permission"
      style={{
        backgroundColor: theme.colors.surface2,
        borderRadius: theme.radius.md,
        padding: theme.spacing.md,
        gap: theme.spacing.sm,
      }}
    >
      <AppText variant="heading">{t('home.overlayPermissionTitle')}</AppText>
      <AppText tone="muted">{t('home.overlayPermissionBody')}</AppText>
      <Button
        testID="overlay-permission-open"
        variant="secondary"
        label={t('home.overlayPermissionButton')}
        onPress={openOverlaySettings}
      />
    </View>
  );
}

const NOTICE_KEYS = {
  captureCanceled: 'home.captureCanceled',
  unavailable: 'home.unavailable',
  failed: 'common.errorBody',
} as const;

/** Ana ekran: durum, Başlat/Durdur (§2). Uygulama kendiliğinden analiz etmez; baloncuk yalnızca dokunuşla çalışır. */
export default function HomeScreen() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  const expire = useSession((s) => s.expire);
  const me = useQuery({ queryKey: ['me'], queryFn: fetchMe });
  const { status, notice, start, stop, refresh } = useOverlaySession();
  const credits = useCredits();

  useEffect(() => {
    if (me.error instanceof SessionExpiredError) {
      expire();
    }
  }, [me.error, expire]);

  useEffect(() => {
    // §2/§9: girişten sonraki ilk açılışta tur otomatik başlar; sunucu tamamlandı diyorsa bir daha çıkmaz.
    if (me.data && shouldAutoStartTour(me.data.preferences.tourCompleted)) {
      router.replace('/tour');
    }
  }, [me.data]);

  useEffect(() => {
    // Kullanıcı izin sayfasından dönünce izin/oturum durumu yeniden okunur.
    const sub = AppState.addEventListener('change', (next) => {
      if (next === 'active') refresh();
    });
    return () => sub.remove();
  }, [refresh]);

  const onStart = async () => {
    // Hak yoksa öneri uçları 402 döner; Başlat önce mağazaya götürür (bakiye yine sunucuda doğrulanır).
    if (credits.data && !credits.data.unlimited && credits.data.balance <= 0) {
      router.push('/store');
      return;
    }
    if ((await start()) === 'needsConsent') {
      router.push('/capture-consent');
    }
  };

  const active = status === 'active';
  const noticeKey = notice && notice !== 'overlayPermission' ? NOTICE_KEYS[notice] : null;

  return (
    <Screen
      footer={
        <>
          <Button
            testID={active ? 'overlay-stop' : 'overlay-start'}
            variant={active ? 'secondary' : 'primary'}
            label={active ? t('home.stop') : t('home.start')}
            pending={status === 'starting'}
            onPress={active ? stop : () => void onStart()}
          />
          <Button
            testID="open-settings"
            variant="ghost"
            label={t('home.settings')}
            onPress={() => router.push('/settings')}
          />
        </>
      }
    >
      <Wordmark />
      <View
        style={{
          backgroundColor: theme.colors.surface,
          borderRadius: theme.radius.md,
          padding: theme.spacing.md,
          gap: theme.spacing.sm,
        }}
      >
        {me.isPending ? (
          <ProfileSkeleton />
        ) : me.isError ? (
          <ErrorView onRetry={() => void me.refetch()} />
        ) : (
          <>
            <AppText variant="heading" accessibilityRole="header">
              {t('home.title')}
            </AppText>
            <AppText tone="muted" testID="member-since">
              {t('home.memberSince', { date: formatDate(me.data.createdAt, i18n.language) })}
            </AppText>
          </>
        )}
      </View>
      <CreditsCard />
      <AppText testID="overlay-status" accessibilityLiveRegion="polite">
        {active ? t('home.statusActive') : t('home.statusInactive')}
      </AppText>
      {notice === 'overlayPermission' ? <OverlayPermissionCard /> : null}
      {noticeKey ? (
        <AppText testID="overlay-notice" tone="danger" accessibilityLiveRegion="polite">
          {t(noticeKey)}
        </AppText>
      ) : null}
    </Screen>
  );
}
