/**
 * Native overlay kaynaklarının üretimi (PRODUCT_PROMPT §10, ADR-029): `strings.xml` çeviri JSON'undan,
 * `OverlayTokens.kt` tema token'larından. Tek kaynak JS tarafıdır; üretilen dosyalar elle düzenlenmez.
 * Saf fonksiyonlar: hem `generate-native-resources.mjs` (Node tip ayıklama) hem Jest tazelik testi kullanır.
 * Bu dosya başka modül içe aktarmaz (Node'un tip ayıklamasıyla doğrudan çalışsın diye).
 */

export type LocaleTree = { [key: string]: string | LocaleTree };

/** Overlay'in kullandığı ad alanları; geri kalan anahtarlar yalnızca JS'tedir. */
export const NATIVE_NAMESPACES = ['common', 'overlay'] as const;

export const GENERATED_HEADER =
  'ÜRETİLDİ: elle düzenleme. Kaynak: mobile/src/i18n/locales ve mobile/src/theme/tokens.ts; komut: npm run generate:native';

export function flattenLocale(tree: LocaleTree, prefix = ''): [string, string][] {
  return Object.entries(tree).flatMap(([key, value]): [string, string][] => {
    const full = prefix ? `${prefix}.${key}` : key;
    return typeof value === 'string' ? [[full, value]] : flattenLocale(value, full);
  });
}

/** `overlay.errors.moreFlirty` → `overlay_errors_more_flirty` (Android kaynak adı). */
export function toAndroidName(key: string): string {
  return key
    .split('.')
    .map((part) => part.replace(/([a-z0-9])([A-Z])/g, '$1_$2').toLowerCase())
    .join('_');
}

/**
 * i18next metnini Android string kaynağına çevirir: `{{ad}}` → `%1$s` (geçiş sırasıyla), XML ve
 * Android özel karakterleri kaçırılır. Sonuç düz metindir; HTML/biçim yorumlanmaz.
 */
export function toAndroidString(value: string): string {
  const order: string[] = [];
  const escaped = value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/\\/g, '\\\\')
    .replace(/'/g, "\\'")
    .replace(/"/g, '\\"')
    .replace(/\n/g, '\\n')
    .replace(/%/g, value.includes('{{') ? '%%' : '%')
    .replace(/^([@?])/, '\\$1');
  return escaped.replace(/{{\s*(\w+)\s*}}/g, (_match, name: string) => {
    let index = order.indexOf(name);
    if (index === -1) {
      order.push(name);
      index = order.length - 1;
    }
    return `%${index + 1}$s`;
  });
}

export function renderStringsXml(locale: LocaleTree): string {
  const entries = NATIVE_NAMESPACES.flatMap((ns) => {
    const subtree = locale[ns];
    return subtree && typeof subtree !== 'string' ? flattenLocale(subtree, ns) : [];
  });
  const lines = entries.map(
    ([key, value]) => `  <string name="${toAndroidName(key)}">${toAndroidString(value)}</string>`,
  );
  return [
    '<?xml version="1.0" encoding="utf-8"?>',
    `<!-- ${GENERATED_HEADER} -->`,
    '<resources>',
    ...lines,
    '</resources>',
    '',
  ].join('\n');
}

type ColorSet = { [name: string]: string };

function kotlinColor(hex: string): string {
  const match = /^#([0-9A-Fa-f]{6})$/.exec(hex);
  if (!match?.[1]) {
    throw new Error(`Renk #RRGGBB olmalı: ${hex}`);
  }
  return `Color(0xFF${match[1].toUpperCase()})`;
}

function kotlinBlock(entries: [string, number][], unit: string): string {
  return entries.map(([name, value]) => `  val ${name} = ${value}${unit}`).join('\n');
}

export type TokenInput = {
  colors: { light: ColorSet; dark: ColorSet };
  spacing: { [name: string]: number };
  radius: { [name: string]: number };
  minTouchSize: number;
  skeletonTiming: { showDelayMs: number; shimmerDurationMs: number };
  typography: { [variant: string]: { fontSize: number; lineHeight: number } };
};

/** `tokens.ts` → Compose renk/ölçü nesneleri. Overlay paneli uygulama temasıyla aynı değerleri kullanır (§10). */
export function renderKotlinTokens(tokens: TokenInput): string {
  const names = Object.keys(tokens.colors.light);
  const darkNames = Object.keys(tokens.colors.dark);
  if (names.join() !== darkNames.join()) {
    throw new Error('Açık ve koyu temada renk adları aynı olmalı.');
  }
  const scheme = (set: ColorSet) =>
    names.map((name) => `    ${name} = ${kotlinColor(set[name] ?? '')},`).join('\n');
  const spacing = Object.entries(tokens.spacing);
  const radius = Object.entries(tokens.radius).filter(([name]) => name !== 'pill');
  return [
    `// ${GENERATED_HEADER}`,
    'package ai.copcatan.overlay.generated',
    '',
    'import androidx.compose.runtime.Immutable',
    'import androidx.compose.ui.graphics.Color',
    'import androidx.compose.ui.unit.dp',
    'import androidx.compose.ui.unit.sp',
    '',
    '@Immutable',
    'data class OverlayColors(',
    names.map((name) => `  val ${name}: Color,`).join('\n'),
    ')',
    '',
    'object OverlayTokens {',
    '  val light = OverlayColors(',
    scheme(tokens.colors.light),
    '  )',
    '',
    '  val dark = OverlayColors(',
    scheme(tokens.colors.dark),
    '  )',
    '}',
    '',
    'object OverlaySpacing {',
    kotlinBlock(spacing, '.dp'),
    '}',
    '',
    'object OverlayRadius {',
    kotlinBlock(radius, '.dp'),
    '}',
    '',
    'object OverlayType {',
    Object.entries(tokens.typography)
      .map(
        ([name, t]) =>
          `  val ${name}Size = ${t.fontSize}.sp\n  val ${name}Line = ${t.lineHeight}.sp`,
      )
      .join('\n'),
    '}',
    '',
    'object OverlayTiming {',
    `  const val MIN_TOUCH_DP = ${tokens.minTouchSize}`,
    `  const val SKELETON_SHOW_DELAY_MS = ${tokens.skeletonTiming.showDelayMs}L`,
    `  const val SKELETON_SHIMMER_MS = ${tokens.skeletonTiming.shimmerDurationMs}`,
    '}',
    '',
  ].join('\n');
}

/** Üretilen dosyaların repo içi yolları (mobile/ köküne göre). */
export const OUTPUTS = {
  stringsDefault: 'modules/overlay/android/src/main/res/values/strings.xml',
  stringsTr: 'modules/overlay/android/src/main/res/values-tr/strings.xml',
  kotlinTokens:
    'modules/overlay/android/src/main/java/ai/copcatan/overlay/generated/OverlayTokens.kt',
} as const;
