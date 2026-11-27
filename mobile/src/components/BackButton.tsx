import { router } from 'expo-router';
import { Pressable } from 'react-native';
import { useTranslation } from 'react-i18next';

import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';
import { AppText } from './AppText';

/** Üst sol "Geri": geçmiş yoksa (derin bağlantıyla açılış) ana ekrana döner. Donanım geri tuşu da çalışmaya devam eder. */
export function BackButton() {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <Pressable
      testID="back"
      accessibilityRole="button"
      accessibilityLabel={t('common.back')}
      hitSlop={theme.spacing.sm}
      onPress={() => (router.canGoBack() ? router.back() : router.replace('/'))}
      style={{
        minHeight: minTouchSize,
        alignSelf: 'flex-start',
        justifyContent: 'center',
        paddingRight: theme.spacing.md,
      }}
    >
      <AppText variant="label" tone="primary">
        {`← ${t('common.back')}`}
      </AppText>
    </Pressable>
  );
}
