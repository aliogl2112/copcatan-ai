import { router } from 'expo-router';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { formatDate } from '../i18n';
import { useTheme } from '../theme/ThemeProvider';
import type { SubscriptionStatus } from './billingApi';
import { planName } from './labels';
import { useSubscription } from './useSubscription';

function statusLine(
  t: ReturnType<typeof useTranslation>['t'],
  s: SubscriptionStatus,
  language: string,
): string {
  const date = s.expiresAt ? formatDate(s.expiresAt, language) : '';
  const plan = planName(t, s.plan);
  switch (s.status) {
    case 'trial':
      return t('subscription.trial', { date });
    case 'active':
      return t('subscription.active', { plan, date });
    case 'canceled':
      return t('subscription.canceled', { plan, date });
    case 'grace':
      return t('subscription.grace', { date });
    case 'on_hold':
      return t('subscription.onHold');
    case 'expired':
      return t('subscription.expired');
    case 'revoked':
      return t('subscription.revoked');
    case 'none':
      return t('subscription.none');
  }
}

/** Ana ekranda deneme/abonelik durumu ve kalan analiz (§2). Yüklenirken aynı yerleşimde skeleton. */
export function SubscriptionCard() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  const subscription = useSubscription();

  return (
    <View
      testID="subscription-card"
      style={{
        backgroundColor: theme.colors.surface,
        borderRadius: theme.radius.md,
        padding: theme.spacing.md,
        gap: theme.spacing.sm,
      }}
    >
      <AppText variant="heading" accessibilityRole="header">
        {t('subscription.title')}
      </AppText>
      {subscription.isPending ? (
        <SkeletonRegion>
          <View style={{ gap: theme.spacing.sm }}>
            <Skeleton height={theme.typography.body.lineHeight} width="80%" />
            <Skeleton height={theme.typography.body.lineHeight} width="55%" />
          </View>
        </SkeletonRegion>
      ) : subscription.isError ? (
        <ErrorView onRetry={() => void subscription.refetch()} />
      ) : (
        <>
          <AppText
            testID="subscription-status"
            tone={
              subscription.data.status === 'grace' || subscription.data.status === 'on_hold'
                ? 'danger'
                : 'default'
            }
          >
            {statusLine(t, subscription.data, i18n.language)}
          </AppText>
          {subscription.data.quota ? (
            <AppText tone="muted" testID="subscription-quota">
              {t(
                subscription.data.quota.isTrial ? 'subscription.quotaTrial' : 'subscription.quota',
                {
                  remaining: subscription.data.quota.remaining,
                  limit: subscription.data.quota.limit,
                },
              )}
            </AppText>
          ) : null}
          {subscription.data.entitled ? null : (
            <Button
              testID="subscription-subscribe"
              variant="secondary"
              label={t('subscription.subscribe')}
              onPress={() => router.push('/paywall')}
            />
          )}
        </>
      )}
    </View>
  );
}
