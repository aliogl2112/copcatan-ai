import { Pressable, View } from 'react-native';

import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';
import { AppText } from './AppText';

type Props = {
  label: string;
  checked: boolean;
  onChange: (next: boolean) => void;
  testID?: string;
};

export function Checkbox({ label, checked, onChange, testID }: Props) {
  const theme = useTheme();
  return (
    <Pressable
      testID={testID}
      accessibilityRole="checkbox"
      accessibilityState={{ checked }}
      accessibilityLabel={label}
      onPress={() => onChange(!checked)}
      style={{ minHeight: minTouchSize, flexDirection: 'row', alignItems: 'center', gap: 12 }}
    >
      <View
        style={{
          width: 24,
          height: 24,
          borderRadius: 6,
          borderWidth: 2,
          borderColor: checked ? theme.colors.primary : theme.colors.textMuted,
          backgroundColor: checked ? theme.colors.primary : 'transparent',
          alignItems: 'center',
          justifyContent: 'center',
        }}
      >
        {checked ? (
          <AppText variant="caption" tone="onPrimary" importantForAccessibility="no">
            ✓
          </AppText>
        ) : null}
      </View>
      <AppText style={{ flex: 1 }}>{label}</AppText>
    </Pressable>
  );
}
