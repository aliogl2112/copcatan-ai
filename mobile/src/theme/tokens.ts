/**
 * Tasarım token'larının TEK kaynağı (PRODUCT_PROMPT §10). Renk, boşluk, köşe, yazı burada tanımlanır;
 * bileşenler sabit değer yazmaz, `useTheme()` üzerinden okur. Native overlay (F5) aynı değerleri kullanır.
 */

export type ColorScheme = 'light' | 'dark';

export type ColorTokens = {
  primary: string;
  /** Metin olarak kullanılan primary; açık temada tintli yüzeylerde AA için koyulaştırıldı (§10). */
  primaryText: string;
  onPrimary: string;
  secondary: string;
  accent: string;
  background: string;
  surface: string;
  surface2: string;
  text: string;
  textMuted: string;
  border: string;
  danger: string;
  skeletonBase: string;
  skeletonHighlight: string;
  toneDistant: string;
  toneFriendly: string;
  toneBold: string;
  toneFlirty: string;
};

/**
 * §10 değerleri. `primary` açık temada `#D81B60`, metin/zemin çiftleri WCAG AA'yı geçer
 * (`__tests__/theme.test.ts` her çifti doğrular). `onPrimary` ve `danger` §10'da yok; AA'ya göre seçildi.
 */
export const colors: Record<ColorScheme, ColorTokens> = {
  light: {
    primary: '#D81B60',
    primaryText: '#C2185B',
    onPrimary: '#FFFFFF',
    secondary: '#6D28D9',
    accent: '#FFC83D',
    background: '#FFF8FA',
    surface: '#FFFFFF',
    surface2: '#F5ECF2',
    text: '#1B1124',
    textMuted: '#6B5A78',
    border: '#E4D6E0',
    danger: '#B42318',
    skeletonBase: '#EFE3EB',
    skeletonHighlight: '#F9F3F7',
    toneDistant: '#0EA5A4',
    toneFriendly: '#16A34A',
    toneBold: '#F97316',
    toneFlirty: '#D81B60',
  },
  dark: {
    primary: '#FF5C93',
    primaryText: '#FF5C93',
    onPrimary: '#1B1124',
    secondary: '#A78BFA',
    accent: '#FFD166',
    background: '#0F0A14',
    surface: '#1A1322',
    surface2: '#251B30',
    text: '#F6EFFA',
    textMuted: '#A99BB8',
    border: '#3A2D47',
    danger: '#FF8A80',
    skeletonBase: '#251B30',
    skeletonHighlight: '#33263F',
    toneDistant: '#2DD4BF',
    toneFriendly: '#4ADE80',
    toneBold: '#FB923C',
    toneFlirty: '#FF5C93',
  },
};

/**
 * Spotlight Tour karartma zemini (§9). Yarı saydam olduğu için native token üreticisine (hex) girmez,
 * `colors` dışında tutulur.
 */
export const scrim: Record<ColorScheme, string> = {
  light: 'rgba(27, 17, 36, 0.72)',
  dark: 'rgba(0, 0, 0, 0.78)',
};

/** Tur geçiş süresi (ms); reduce-motion açıkken 0 (§9). */
export const tourMotion = { durationMs: 280 } as const;

/** 8 pt grid. */
export const spacing = { xs: 4, sm: 8, md: 16, lg: 24, xl: 32, xxl: 48 } as const;

export const radius = { sm: 8, md: 16, lg: 24, pill: 999 } as const;

/** En az dokunma alanı (dp), §10. */
export const minTouchSize = 48;

/** Plus Jakarta Sans ağırlıkları; `expo-font` ile paketlenir (ADR-023). */
export const fontFamily = {
  regular: 'PlusJakartaSans_400Regular',
  medium: 'PlusJakartaSans_500Medium',
  semibold: 'PlusJakartaSans_600SemiBold',
  bold: 'PlusJakartaSans_700Bold',
  extrabold: 'PlusJakartaSans_800ExtraBold',
} as const;

export const typography = {
  display: { fontFamily: fontFamily.extrabold, fontSize: 32, lineHeight: 40 },
  title: { fontFamily: fontFamily.bold, fontSize: 24, lineHeight: 32 },
  heading: { fontFamily: fontFamily.semibold, fontSize: 18, lineHeight: 24 },
  body: { fontFamily: fontFamily.regular, fontSize: 16, lineHeight: 24 },
  label: { fontFamily: fontFamily.semibold, fontSize: 16, lineHeight: 24 },
  caption: { fontFamily: fontFamily.medium, fontSize: 13, lineHeight: 18 },
} as const;

export type TypographyVariant = keyof typeof typography;

/** Marka degradesi: secondary → primary, 135°. */
export const brandGradientAngle = 135;

/** Skeleton zamanlamaları (§10): 150 ms'den hızlı yanıtta hiç görünmez. */
export const skeletonTiming = { showDelayMs: 150, shimmerDurationMs: 1200 } as const;

export type Theme = {
  scheme: ColorScheme;
  colors: ColorTokens;
  spacing: typeof spacing;
  radius: typeof radius;
  typography: typeof typography;
};

export function buildTheme(scheme: ColorScheme): Theme {
  return { scheme, colors: colors[scheme], spacing, radius, typography };
}
