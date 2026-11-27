import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { useTheme } from '../theme/ThemeProvider';
import { AppText } from './AppText';
import { Button } from './Button';

/** Skeleton hata durumunda bu görünüme döner: "Tekrar dene" düğmeli (§10). */
export function ErrorView({ onRetry, message }: { onRetry: () => void; message?: string }) {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <View accessibilityRole="alert" style={{ gap: theme.spacing.sm }} testID="error-view">
      <AppText variant="heading">{t('common.errorTitle')}</AppText>
      <AppText tone="muted">{message ?? t('common.errorBody')}</AppText>
      <Button label={t('common.retry')} onPress={onRetry} variant="secondary" />
    </View>
  );
}
