import type { ReactNode } from 'react';
import { ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { useTheme } from '../theme/ThemeProvider';
import { BackButton } from './BackButton';

type Props = {
  children: ReactNode;
  /** Başparmakla erişilen alt eylemler (§10). */
  footer?: ReactNode;
  /** Alt sayfalarda (ayarlar, paywall, rıza) sol üstte "Geri" gösterir. */
  back?: boolean;
};

/** Edge-to-edge güvenli alan + kaydırılabilir içerik; %200 yazı ölçeğinde de taşmaz. */
export function Screen({ children, footer, back }: Props) {
  const theme = useTheme();
  return (
    <SafeAreaView
      style={[styles.root, { backgroundColor: theme.colors.background }]}
      edges={['top', 'bottom', 'left', 'right']}
    >
      {back ? (
        <View style={{ paddingHorizontal: theme.spacing.lg, paddingTop: theme.spacing.sm }}>
          <BackButton />
        </View>
      ) : null}
      <ScrollView
        contentContainerStyle={{ padding: theme.spacing.lg, gap: theme.spacing.md }}
        keyboardShouldPersistTaps="handled"
      >
        {children}
      </ScrollView>
      {footer ? (
        <View style={{ padding: theme.spacing.lg, gap: theme.spacing.sm }}>{footer}</View>
      ) : null}
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({ root: { flex: 1 } });
