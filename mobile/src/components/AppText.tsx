import type { ComponentRef, Ref } from 'react';
import { Text, type TextProps } from 'react-native';

import { useTheme } from '../theme/ThemeProvider';
import type { TypographyVariant } from '../theme/tokens';

type Props = TextProps & {
  variant?: TypographyVariant;
  tone?: 'default' | 'muted' | 'primary' | 'danger' | 'onPrimary';
  /** TalkBack odağını taşımak için (ör. tur başlığı, §9). */
  ref?: Ref<ComponentRef<typeof Text>>;
};

/**
 * Tüm metinler bu bileşenden geçer: yazı tipi ve renk token'dan gelir. Yazı ölçeklemesi açık kalır
 * (§10, %200'e kadar). LLM çıktısı (F5) da yalnızca bu düz `Text` ile gösterilir.
 */
export function AppText({ variant = 'body', tone = 'default', style, ...rest }: Props) {
  const theme = useTheme();
  const color = {
    default: theme.colors.text,
    muted: theme.colors.textMuted,
    primary: theme.colors.primaryText,
    danger: theme.colors.danger,
    onPrimary: theme.colors.onPrimary,
  }[tone];
  return (
    <Text
      maxFontSizeMultiplier={2}
      style={[theme.typography[variant], { color }, style]}
      {...rest}
    />
  );
}
