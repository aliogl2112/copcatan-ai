import { useEffect, useState, type ReactNode } from 'react';
import { View, type DimensionValue, type StyleProp, type ViewStyle } from 'react-native';
import Animated, {
  cancelAnimation,
  interpolateColor,
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withRepeat,
  withTiming,
} from 'react-native-reanimated';
import { useTranslation } from 'react-i18next';

import { useTheme } from '../theme/ThemeProvider';
import { skeletonTiming } from '../theme/tokens';

/**
 * Gecikmeden sonra `true` olur. Yanıt 150 ms'den hızlıysa skeleton hiç görünmez (titreme yok, §10).
 */
export function useDelayedVisible(delayMs: number = skeletonTiming.showDelayMs): boolean {
  const [visible, setVisible] = useState(delayMs <= 0);
  useEffect(() => {
    if (delayMs <= 0) {
      return undefined;
    }
    const timer = setTimeout(() => setVisible(true), delayMs);
    return () => clearTimeout(timer);
  }, [delayMs]);
  return visible;
}

type SkeletonProps = {
  width?: DimensionValue;
  height: number;
  radius?: number;
  style?: StyleProp<ViewStyle>;
  /** Test ve önizleme için; varsayılan 150 ms. */
  delayMs?: number;
};

/**
 * Projedeki TEK yükleme göstergesi (spinner yasak, ADR-003). Gerçek içeriğin boyutunu taklit eder:
 * gecikme süresince aynı boyutta boş alan tutar, böylece yerleşim zıplamaz. Reanimated ile parıltı;
 * reduce-motion açıksa statik blok.
 */
export function Skeleton({ width = '100%', height, radius, style, delayMs }: SkeletonProps) {
  const theme = useTheme();
  const visible = useDelayedVisible(delayMs);
  const reduceMotion = useReducedMotion();
  const progress = useSharedValue(0);
  const base = theme.colors.skeletonBase;
  const highlight = theme.colors.skeletonHighlight;

  useEffect(() => {
    if (!visible || reduceMotion) {
      return undefined;
    }
    progress.value = withRepeat(
      withTiming(1, { duration: skeletonTiming.shimmerDurationMs }),
      -1,
      true,
    );
    return () => cancelAnimation(progress);
  }, [visible, reduceMotion, progress]);

  const animated = useAnimatedStyle(() => ({
    backgroundColor: interpolateColor(progress.value, [0, 1], [base, highlight]),
  }));

  const box: ViewStyle = { width, height, borderRadius: radius ?? theme.radius.sm };

  if (!visible) {
    return <View testID="skeleton-placeholder" style={[box, style]} />;
  }
  if (reduceMotion) {
    return <View testID="skeleton" style={[box, { backgroundColor: base }, style]} />;
  }
  return (
    <Animated.View testID="skeleton" style={[box, { backgroundColor: base }, animated, style]} />
  );
}

/** Bir skeleton grubunu TalkBack için tek "Yükleniyor" bölgesi yapar. */
export function SkeletonRegion({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <View
      accessible
      accessibilityLabel={t('common.loading')}
      accessibilityState={{ busy: true }}
      testID="skeleton-region"
    >
      {children}
    </View>
  );
}
