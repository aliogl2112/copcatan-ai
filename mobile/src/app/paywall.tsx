import { useQuery, useQueryClient } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { Linking, Pressable, View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { getPlansAsync } from '../../modules/billing';
import { subscriptionQueryKey } from '../billing/billingApi';
import { planName, recurringPrice } from '../billing/labels';
import { buildPlans, manageSubscriptionUrl, type Plan, type PlanId } from '../billing/plans';
import {
  purchasePlan,
  restoreAll,
  type PurchaseOutcome,
  type RestoreOutcome,
} from '../billing/purchase';
import { useSubscription } from '../billing/useSubscription';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';

const MESSAGE = {
  pending: 'paywall.pending',
  unavailable: 'paywall.unavailable',
  network: 'paywall.network',
  failed: 'paywall.failed',
  restored: 'paywall.restored',
  nothing: 'paywall.nothing',
} as const;

type Message = keyof typeof MESSAGE;

/** Plan kartlarıyla aynı ölçüde skeleton (yerleşim zıplaması yok, §10). */
function PlansSkeleton() {
  const theme = useTheme();
  return (
    <SkeletonRegion>
      <View style={{ gap: theme.spacing.sm }} testID="paywall-skeleton">
        {[0, 1, 2].map((i) => (
          <Skeleton key={i} height={minTouchSize * 2} radius={theme.radius.md} />
        ))}
        <Skeleton height={theme.typography.body.lineHeight * 3} />
      </View>
    </SkeletonRegion>
  );
}

function PlanCard({
  plan,
  selected,
  onSelect,
}: {
  plan: Plan;
  selected: boolean;
  onSelect: () => void;
}) {
  const { t } = useTranslation();
  const theme = useTheme();
  const price = recurringPrice(t, plan);
  return (
    <Pressable
      testID={`paywall-plan-${plan.id}`}
      accessibilityRole="radio"
      accessibilityState={{ selected }}
      onPress={onSelect}
      style={{
        minHeight: minTouchSize * 2,
        padding: theme.spacing.md,
        gap: theme.spacing.xs,
        borderRadius: theme.radius.md,
        borderWidth: selected ? 2 : 1,
        borderColor: selected ? theme.colors.primary : theme.colors.border,
        backgroundColor: selected ? theme.colors.surface2 : theme.colors.surface,
      }}
    >
      <View
        style={{
          flexDirection: 'row',
          flexWrap: 'wrap',
          alignItems: 'center',
          gap: theme.spacing.sm,
        }}
      >
        <AppText variant="label">{planName(t, plan.id)}</AppText>
        {plan.bestValue ? (
          <AppText testID={`paywall-best-${plan.id}`} variant="caption" tone="primary">
            {t('paywall.bestValue')}
          </AppText>
        ) : null}
        {plan.savingsPercent > 0 ? (
          <AppText variant="caption" tone="muted">
            {t('paywall.savings', { percent: plan.savingsPercent })}
          </AppText>
        ) : null}
      </View>
      <AppText testID={`paywall-price-${plan.id}`}>
        {plan.trialDays ? t('paywall.trialThen', { days: plan.trialDays, price }) : price}
      </AppText>
    </Pressable>
  );
}

/**
 * Paywall (§7, Play politikası): fiyatlar `ProductDetails`'ten, koda gömülü değil; yüklenirken skeleton.
 * Deneme süresi, deneme sonrası fiyat, otomatik yenileme ve iptal yolu seçili plan için açıkça yazılır.
 */
export default function PaywallScreen() {
  const { t } = useTranslation();
  const theme = useTheme();
  const queryClient = useQueryClient();
  const status = useSubscription();
  const productId = status.data?.productId;
  const plans = useQuery({
    queryKey: ['billing-plans', productId],
    queryFn: async () => buildPlans(await getPlansAsync(productId ?? '')),
    enabled: productId !== undefined,
    staleTime: 5 * 60_000,
  });
  const [selectedId, setSelectedId] = useState<PlanId | null>(null);
  const [busy, setBusy] = useState<'purchase' | 'restore' | null>(null);
  const [message, setMessage] = useState<Message | null>(null);

  const list = plans.data ?? [];
  const selected =
    list.find((p) => p.id === selectedId) ?? list.find((p) => p.bestValue) ?? list[0];
  const loading = status.isPending || (plans.isPending && productId !== undefined);
  const failed = status.isError || plans.isError || (plans.isSuccess && list.length === 0);

  const done = async (outcome: PurchaseOutcome | RestoreOutcome) => {
    if (outcome === 'entitled' || outcome === 'restored') {
      await queryClient.invalidateQueries({ queryKey: subscriptionQueryKey });
      if (outcome === 'entitled') {
        router.back();
        return;
      }
    }
    setMessage(outcome === 'canceled' ? null : outcome);
  };

  const onPurchase = async () => {
    if (!selected || !status.data) return;
    setBusy('purchase');
    setMessage(null);
    try {
      await done(await purchasePlan(selected, status.data));
    } finally {
      setBusy(null);
    }
  };

  const onRestore = async () => {
    if (!status.data) return;
    setBusy('restore');
    setMessage(null);
    try {
      await done(await restoreAll(status.data.productId));
    } finally {
      setBusy(null);
    }
  };

  const price = selected ? recurringPrice(t, selected) : '';
  return (
    <Screen
      back
      footer={
        <>
          <Button
            testID="paywall-purchase"
            label={selected?.trialDays ? t('paywall.ctaTrial') : t('paywall.cta')}
            disabled={!selected || busy !== null}
            pending={busy === 'purchase'}
            onPress={() => void onPurchase()}
          />
          <Button
            testID="paywall-restore"
            variant="ghost"
            label={t('paywall.restore')}
            disabled={!status.data || busy !== null}
            pending={busy === 'restore'}
            onPress={() => void onRestore()}
          />
          <Button
            testID="paywall-close"
            variant="ghost"
            label={t('paywall.notNow')}
            onPress={() => router.back()}
          />
        </>
      }
    >
      <AppText variant="title" accessibilityRole="header">
        {selected?.trialDays
          ? t('paywall.titleTrial', { days: selected.trialDays })
          : t('paywall.title')}
      </AppText>
      <AppText tone="muted">{t('paywall.subtitle')}</AppText>
      {loading ? (
        <PlansSkeleton />
      ) : failed ? (
        <ErrorView
          onRetry={() => void (status.isError ? status.refetch() : plans.refetch())}
          message={plans.isError || list.length === 0 ? t('paywall.unavailable') : undefined}
        />
      ) : (
        <>
          <View
            accessibilityRole="radiogroup"
            accessibilityLabel={t('paywall.plans')}
            style={{ gap: theme.spacing.sm }}
          >
            {list.map((plan) => (
              <PlanCard
                key={plan.id}
                plan={plan}
                selected={plan.id === selected?.id}
                onSelect={() => setSelectedId(plan.id)}
              />
            ))}
          </View>
          <AppText testID="paywall-disclosure" variant="caption" tone="muted">
            {selected?.trialDays
              ? t('paywall.disclosureTrial', { days: selected.trialDays, price })
              : t('paywall.disclosure', { price })}
          </AppText>
          <AppText testID="paywall-cancel-path" variant="caption" tone="muted">
            {t('paywall.cancelPath')}
          </AppText>
          <Button
            testID="paywall-manage"
            variant="ghost"
            label={t('paywall.manage')}
            onPress={() =>
              void Linking.openURL(
                manageSubscriptionUrl(status.data?.productId, status.data?.packageName),
              )
            }
          />
        </>
      )}
      {message ? (
        <AppText
          testID="paywall-message"
          tone={message === 'restored' ? 'default' : 'danger'}
          accessibilityLiveRegion="polite"
        >
          {t(MESSAGE[message])}
        </AppText>
      ) : null}
    </Screen>
  );
}
