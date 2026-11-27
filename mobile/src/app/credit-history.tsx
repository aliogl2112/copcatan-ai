import { useQuery } from '@tanstack/react-query';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { fetchLedger, type LedgerEntry } from '../billing/billingApi';
import { AppText } from '../components/AppText';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { formatDate } from '../i18n';
import { useTheme } from '../theme/ThemeProvider';

const KIND = {
  welcome: 'credits.kindWelcome',
  purchase: 'credits.kindPurchase',
  consume: 'credits.kindConsume',
  refund: 'credits.kindRefund',
  void: 'credits.kindVoid',
  other: 'credits.kindOther',
} as const satisfies Record<LedgerEntry['kind'], string>;

/** Hak geçmişi: sunucu defterinin son 50 hareketi (salt okunur). */
export default function CreditHistoryScreen() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  const ledger = useQuery({ queryKey: ['credit-ledger'], queryFn: fetchLedger });

  return (
    <Screen back>
      <AppText variant="title" accessibilityRole="header">
        {t('credits.history')}
      </AppText>
      {ledger.isPending ? (
        <SkeletonRegion>
          <View style={{ gap: theme.spacing.sm }}>
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} height={theme.typography.body.lineHeight * 2} />
            ))}
          </View>
        </SkeletonRegion>
      ) : ledger.isError ? (
        <ErrorView onRetry={() => void ledger.refetch()} />
      ) : ledger.data.length === 0 ? (
        <AppText tone="muted">{t('credits.historyEmpty')}</AppText>
      ) : (
        <View accessibilityRole="list" style={{ gap: theme.spacing.sm }}>
          {ledger.data.map((entry, index) => (
            <View
              key={`${entry.createdAt}-${index}`}
              testID="ledger-entry"
              style={{
                flexDirection: 'row',
                justifyContent: 'space-between',
                gap: theme.spacing.sm,
              }}
            >
              <View style={{ flexShrink: 1 }}>
                <AppText>{t(KIND[entry.kind] ?? KIND.other)}</AppText>
                <AppText variant="caption" tone="muted">
                  {formatDate(entry.createdAt, i18n.language)}
                </AppText>
              </View>
              <AppText variant="label" tone={entry.delta < 0 ? 'danger' : 'primary'}>
                {entry.delta > 0 ? `+${entry.delta}` : `${entry.delta}`}
              </AppText>
            </View>
          ))}
        </View>
      )}
    </Screen>
  );
}
