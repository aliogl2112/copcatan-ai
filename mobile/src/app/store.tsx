import { useQuery, useQueryClient } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { Pressable, View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { getProductsAsync } from '../../modules/billing';
import { creditsQueryKey } from '../billing/billingApi';
import { buildPackages, formatPerCredit, type PackageCard } from '../billing/packages';
import {
  buyPackage,
  restoreUnconsumed,
  type PurchaseOutcome,
  type RestoreOutcome,
} from '../billing/purchase';
import { useCredits } from '../billing/useCredits';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';

const MESSAGE = {
  pending: 'store.pending',
  unavailable: 'store.unavailable',
  network: 'store.network',
  failed: 'store.failed',
  credited: 'store.credited',
  restored: 'store.restored',
  nothing: 'store.nothing',
} as const;

type Message = keyof typeof MESSAGE;

function PackagesSkeleton() {
  const theme = useTheme();
  return (
    <SkeletonRegion>
      <View style={{ gap: theme.spacing.sm }} testID="store-skeleton">
        {[0, 1, 2, 3].map((i) => (
          <Skeleton key={i} height={minTouchSize * 2} radius={theme.radius.md} />
        ))}
      </View>
    </SkeletonRegion>
  );
}

function PackageRow({
  card,
  busy,
  onBuy,
}: {
  card: PackageCard;
  busy: boolean;
  onBuy: () => void;
}) {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  return (
    <Pressable
      testID={`store-package-${card.productId}`}
      accessibilityRole="button"
      accessibilityLabel={`${t('store.credits', { value: card.credits })}, ${card.price.formattedPrice}`}
      disabled={busy}
      onPress={onBuy}
      style={{
        minHeight: minTouchSize * 2,
        padding: theme.spacing.md,
        gap: theme.spacing.xs,
        borderRadius: theme.radius.md,
        borderWidth: card.bestValue ? 2 : 1,
        borderColor: card.bestValue ? theme.colors.primary : theme.colors.border,
        backgroundColor: theme.colors.surface,
        opacity: busy ? 0.6 : 1,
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
        <AppText variant="label">{t('store.credits', { value: card.credits })}</AppText>
        {card.bestValue ? (
          <AppText testID={`store-best-${card.productId}`} variant="caption" tone="primary">
            {t('store.bestValue')}
          </AppText>
        ) : null}
        {card.savingsPercent > 0 ? (
          <AppText variant="caption" tone="muted">
            {t('store.savings', { percent: card.savingsPercent })}
          </AppText>
        ) : null}
      </View>
      <View
        style={{
          flexDirection: 'row',
          flexWrap: 'wrap',
          justifyContent: 'space-between',
          gap: theme.spacing.sm,
        }}
      >
        <AppText testID={`store-price-${card.productId}`} variant="label" tone="primary">
          {card.price.formattedPrice}
        </AppText>
        <AppText variant="caption" tone="muted">
          {t('store.perCredit', { price: formatPerCredit(card, i18n.language) })}
        </AppText>
      </View>
    </Pressable>
  );
}

/**
 * Mesaj hakkı mağazası (§7, ADR-038): paket hakları sunucudan, fiyatlar Play `ProductDetails`'ten; yüklenirken skeleton.
 * Hakların süresiz/birikimli olduğu, yalnızca başarılı üretimin hak düşürdüğü ve iade koşulu açıkça yazılır.
 */
export default function StoreScreen() {
  const { t } = useTranslation();
  const theme = useTheme();
  const queryClient = useQueryClient();
  const credits = useCredits();
  const packages = credits.data?.packages;
  const products = useQuery({
    queryKey: ['store-products', packages?.map((p) => p.productId).join(',')],
    queryFn: async () =>
      buildPackages(
        packages ?? [],
        await getProductsAsync((packages ?? []).map((p) => p.productId)),
      ),
    enabled: packages !== undefined,
    staleTime: 5 * 60_000,
  });
  const [busy, setBusy] = useState<string | null>(null);
  const [message, setMessage] = useState<Message | null>(null);

  const list = products.data ?? [];
  const loading = credits.isPending || (products.isPending && packages !== undefined);
  const failed = credits.isError || products.isError || (products.isSuccess && list.length === 0);

  const done = async (outcome: PurchaseOutcome | RestoreOutcome) => {
    if (outcome === 'credited' || outcome === 'restored') {
      await queryClient.invalidateQueries({ queryKey: creditsQueryKey });
    }
    setMessage(outcome === 'canceled' ? null : outcome);
  };

  const onBuy = async (productId: string) => {
    if (!credits.data) return;
    setBusy(productId);
    setMessage(null);
    try {
      await done(await buyPackage(productId, credits.data));
    } finally {
      setBusy(null);
    }
  };

  const onRestore = async () => {
    setBusy('restore');
    setMessage(null);
    try {
      await done(await restoreUnconsumed());
    } finally {
      setBusy(null);
    }
  };

  return (
    <Screen
      back
      footer={
        <>
          <Button
            testID="store-restore"
            variant="ghost"
            label={t('store.restore')}
            disabled={busy !== null}
            pending={busy === 'restore'}
            onPress={() => void onRestore()}
          />
          <Button
            testID="store-close"
            variant="ghost"
            label={t('store.notNow')}
            onPress={() => router.back()}
          />
        </>
      }
    >
      <AppText variant="title" accessibilityRole="header">
        {t('store.title')}
      </AppText>
      <AppText tone="muted">{t('store.subtitle')}</AppText>
      {credits.data && !credits.data.unlimited ? (
        <AppText testID="store-balance" tone={credits.data.balance < 0 ? 'danger' : 'default'}>
          {credits.data.balance < 0
            ? t('credits.negative', { value: credits.data.balance })
            : t('credits.balance', { value: credits.data.balance })}
        </AppText>
      ) : null}
      {loading ? (
        <PackagesSkeleton />
      ) : failed ? (
        <ErrorView
          onRetry={() => void (credits.isError ? credits.refetch() : products.refetch())}
          message={products.isError || list.length === 0 ? t('store.unavailable') : undefined}
        />
      ) : (
        <>
          <View accessibilityRole="list" style={{ gap: theme.spacing.sm }}>
            {list.map((card) => (
              <PackageRow
                key={card.productId}
                card={card}
                busy={busy !== null}
                onBuy={() => void onBuy(card.productId)}
              />
            ))}
          </View>
          <AppText testID="store-disclosure" variant="caption" tone="muted">
            {t('store.disclosure')}
          </AppText>
        </>
      )}
      {message ? (
        <AppText
          testID="store-message"
          tone={message === 'credited' || message === 'restored' ? 'default' : 'danger'}
          accessibilityLiveRegion="polite"
        >
          {t(MESSAGE[message])}
        </AppText>
      ) : null}
    </Screen>
  );
}
