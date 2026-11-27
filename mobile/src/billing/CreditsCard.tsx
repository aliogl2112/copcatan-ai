import { router } from 'expo-router';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { useTheme } from '../theme/ThemeProvider';
import { useCredits } from './useCredits';

/** Ana ekranda kalan mesaj hakkı (§2). Yüklenirken aynı yerleşimde skeleton. */
export function CreditsCard() {
  const { t } = useTranslation();
  const theme = useTheme();
  const credits = useCredits();

  return (
    <View
      testID="credits-card"
      style={{
        backgroundColor: theme.colors.surface,
        borderRadius: theme.radius.md,
        padding: theme.spacing.md,
        gap: theme.spacing.sm,
      }}
    >
      <AppText variant="heading" accessibilityRole="header">
        {t('credits.title')}
      </AppText>
      {credits.isPending ? (
        <SkeletonRegion>
          <Skeleton height={theme.typography.body.lineHeight} width="50%" />
        </SkeletonRegion>
      ) : credits.isError ? (
        <ErrorView onRetry={() => void credits.refetch()} />
      ) : (
        <>
          <AppText
            testID="credits-balance"
            tone={credits.data.balance < 0 ? 'danger' : 'default'}
            accessibilityLiveRegion="polite"
          >
            {credits.data.unlimited
              ? t('credits.unlimited')
              : credits.data.balance < 0
                ? t('credits.negative', { value: credits.data.balance })
                : t('credits.balance', { value: credits.data.balance })}
          </AppText>
          {credits.data.unlimited ? null : (
            <Button
              testID="credits-buy"
              variant="secondary"
              label={t('credits.buy')}
              onPress={() => router.push('/store')}
            />
          )}
        </>
      )}
    </View>
  );
}
