import { Pressable, StyleSheet } from 'react-native';
import { useTranslation } from 'react-i18next';

import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';
import { AppText } from './AppText';

type Props = {
  label: string;
  onPress: () => void;
  variant?: 'primary' | 'secondary' | 'ghost';
  disabled?: boolean;
  /** Bekleyen düğme spinner almaz: pasifleşir, etiketi "Hazırlanıyor…" olur (§10). */
  pending?: boolean;
  testID?: string;
};

export function Button({ label, onPress, variant = 'primary', disabled, pending, testID }: Props) {
  const theme = useTheme();
  const { t } = useTranslation();
  const inactive = Boolean(disabled || pending);
  const background =
    variant === 'primary'
      ? theme.colors.primary
      : variant === 'secondary'
        ? theme.colors.surface2
        : 'transparent';
  const tone = variant === 'primary' ? 'onPrimary' : 'primary';
  const text = pending ? t('common.preparing') : label;

  return (
    <Pressable
      testID={testID}
      accessibilityRole="button"
      // Android'de busy true→false sonrası içerik açıklaması "meşgul" olarak takılı kalıyordu; etiket açıkça verilir.
      accessibilityLabel={text}
      accessibilityState={{ disabled: inactive, busy: Boolean(pending) }}
      disabled={inactive}
      onPress={onPress}
      style={({ pressed }) => [
        styles.base,
        {
          backgroundColor: background,
          borderRadius: theme.radius.pill,
          paddingHorizontal: theme.spacing.lg,
          opacity: inactive ? 0.5 : pressed ? 0.85 : 1,
        },
      ]}
    >
      <AppText variant="label" tone={tone}>
        {text}
      </AppText>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  base: {
    minHeight: minTouchSize,
    alignItems: 'center',
    justifyContent: 'center',
  },
});
