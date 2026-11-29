import {
  createContext,
  type ComponentRef,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import {
  StyleSheet,
  View,
  type LayoutRectangle,
  type StyleProp,
  type ViewStyle,
} from 'react-native';
import Animated, {
  useAnimatedStyle,
  useReducedMotion,
  useSharedValue,
  withTiming,
} from 'react-native-reanimated';

import { useTheme } from '../theme/ThemeProvider';
import { scrim, tourMotion } from '../theme/tokens';
import type { TourTargetId } from './steps';

type Rect = Pick<LayoutRectangle, 'x' | 'y' | 'width' | 'height'>;
type Report = (id: TourTargetId, rect: Rect) => void;

const TargetContext = createContext<Report>(() => undefined);

/** Sahnede vurgulanabilir öğe; konumunu pencereye göre ölçüp tura bildirir. */
export function TourTarget({
  id,
  children,
  style,
}: {
  id: TourTargetId;
  children: ReactNode;
  style?: StyleProp<ViewStyle>;
}) {
  const report = useContext(TargetContext);
  const ref = useRef<ComponentRef<typeof View>>(null);
  const measure = useCallback(() => {
    ref.current?.measureInWindow((x, y, width, height) => report(id, { x, y, width, height }));
  }, [id, report]);
  return (
    <View
      ref={ref}
      collapsable={false}
      onLayout={measure}
      style={style}
      testID={`tour-target-${id}`}
    >
      {children}
    </View>
  );
}

type Props = {
  /** Vurgulanacak öğe; yoksa zemin tamamen karartılır. */
  target?: TourTargetId;
  /** Örnek sahne; TalkBack'ten gizlenir, yalnızca balon okunur. */
  scene: ReactNode;
  /** Açıklama balonu. Delik üst yarıdaysa altta, değilse üstte durur. */
  renderBalloon: (placement: 'top' | 'bottom') => ReactNode;
};

/**
 * Spotlight katmanı (§9): karartılmış zemin, vurgulanan öğenin etrafında yuvarlak çerçeveli "delik".
 * Delik dört karartma şeridiyle çizilir (SVG bağımlılığı yok, ADR-060). Geçişler Reanimated ile;
 * reduce-motion açıksa anında.
 */
export function Spotlight({ target, scene, renderBalloon }: Props) {
  const theme = useTheme();
  const reduceMotion = useReducedMotion();
  const rootRef = useRef<ComponentRef<typeof View>>(null);
  const [origin, setOrigin] = useState<Rect | null>(null);
  const [rects, setRects] = useState<Partial<Record<TourTargetId, Rect>>>({});

  const report = useCallback<Report>((id, rect) => {
    setRects((prev) => {
      const old = prev[id];
      if (
        old &&
        old.x === rect.x &&
        old.y === rect.y &&
        old.width === rect.width &&
        old.height === rect.height
      ) {
        return prev;
      }
      return { ...prev, [id]: rect };
    });
  }, []);

  const measureRoot = useCallback(() => {
    rootRef.current?.measureInWindow((x, y, width, height) => setOrigin({ x, y, width, height }));
  }, []);

  const pad = theme.spacing.sm;
  const rect = target ? rects[target] : undefined;
  const hole =
    origin && rect && rect.width > 0
      ? {
          x: Math.max(0, rect.x - origin.x - pad),
          y: Math.max(0, rect.y - origin.y - pad),
          width: rect.width + pad * 2,
          height: rect.height + pad * 2,
        }
      : null;
  const width = origin?.width ?? 0;
  const height = origin?.height ?? 0;

  const hx = useSharedValue(width / 2);
  const hy = useSharedValue(height / 2);
  const hw = useSharedValue(0);
  const hh = useSharedValue(0);
  const sw = useSharedValue(width);
  const sh = useSharedValue(height);

  useEffect(() => {
    const duration = reduceMotion ? 0 : tourMotion.durationMs;
    const next = hole ?? { x: width / 2, y: height / 2, width: 0, height: 0 };
    sw.value = width;
    sh.value = height;
    hx.value = withTiming(next.x, { duration });
    hy.value = withTiming(next.y, { duration });
    hw.value = withTiming(next.width, { duration });
    hh.value = withTiming(next.height, { duration });
  }, [hole?.x, hole?.y, hole?.width, hole?.height, width, height, reduceMotion]); // eslint-disable-line react-hooks/exhaustive-deps

  const topStyle = useAnimatedStyle(() => ({ top: 0, left: 0, right: 0, height: hy.value }));
  const bottomStyle = useAnimatedStyle(() => ({
    left: 0,
    right: 0,
    top: hy.value + hh.value,
    height: Math.max(0, sh.value - hy.value - hh.value),
  }));
  const leftStyle = useAnimatedStyle(() => ({
    left: 0,
    top: hy.value,
    width: hx.value,
    height: hh.value,
  }));
  const rightStyle = useAnimatedStyle(() => ({
    top: hy.value,
    left: hx.value + hw.value,
    width: Math.max(0, sw.value - hx.value - hw.value),
    height: hh.value,
  }));
  const ringStyle = useAnimatedStyle(() => ({
    left: hx.value,
    top: hy.value,
    width: hw.value,
    height: hh.value,
    opacity: hw.value > 0 ? 1 : 0,
  }));

  const dim = { position: 'absolute' as const, backgroundColor: scrim[theme.scheme] };
  const placement = hole && hole.y + hole.height / 2 > height / 2 ? 'top' : 'bottom';

  return (
    <View ref={rootRef} collapsable={false} onLayout={measureRoot} style={styles.root}>
      <TargetContext.Provider value={report}>
        <View
          style={styles.root}
          importantForAccessibility="no-hide-descendants"
          accessibilityElementsHidden
          pointerEvents="none"
        >
          {scene}
        </View>
      </TargetContext.Provider>
      {/* Karartma şeritleri dokunuşu yutar: tur sırasında sahnedeki örnek öğeler çalışmaz. */}
      <Animated.View testID="tour-scrim" style={[dim, topStyle]} />
      <Animated.View style={[dim, bottomStyle]} />
      <Animated.View style={[dim, leftStyle]} />
      <Animated.View style={[dim, rightStyle]} />
      <Animated.View
        testID={hole ? 'tour-hole' : undefined}
        pointerEvents="none"
        style={[
          styles.ring,
          { borderColor: theme.colors.accent, borderRadius: theme.radius.md },
          ringStyle,
        ]}
      />
      <View
        pointerEvents="box-none"
        style={[
          StyleSheet.absoluteFill,
          { justifyContent: placement === 'top' ? 'flex-start' : 'flex-end' },
        ]}
      >
        {renderBalloon(placement)}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1 },
  ring: { position: 'absolute', borderWidth: 2 },
});
