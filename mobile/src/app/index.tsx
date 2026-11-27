import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useEffect } from 'react';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { fetchMe, SessionExpiredError } from '../auth/authApi';
import { useSession } from '../auth/session';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { Wordmark } from '../components/Wordmark';
import { formatDate } from '../i18n';
import { useTheme } from '../theme/ThemeProvider';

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

/** Ana ekran iskeleti. Başlat/Durdur ve baloncuk F5'te gelir. */
export default function HomeScreen() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  const expire = useSession((s) => s.expire);
  const me = useQuery({ queryKey: ['me'], queryFn: fetchMe });

  useEffect(() => {
    if (me.error instanceof SessionExpiredError) {
      expire();
    }
  }, [me.error, expire]);

  return (
    <Screen
      footer={
        <Button
          testID="open-settings"
          variant="secondary"
          label={t('home.settings')}
          onPress={() => router.push('/settings')}
        />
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
      <AppText tone="muted">{t('home.comingSoon')}</AppText>
    </Screen>
  );
}
