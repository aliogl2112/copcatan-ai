import { contrastRatio } from '../src/theme/contrast';
import { resolveScheme } from '../src/theme/ThemeProvider';
import { colors, type ColorScheme, type ColorTokens } from '../src/theme/tokens';

const AA_TEXT = 4.5;

// Ekranlarda kullanılan metin/zemin çiftleri (§10: hepsi WCAG AA).
const TEXT_PAIRS: [keyof ColorTokens, keyof ColorTokens][] = [
  ['text', 'background'],
  ['text', 'surface'],
  ['text', 'surface2'],
  ['textMuted', 'background'],
  ['textMuted', 'surface'],
  ['textMuted', 'surface2'],
  ['primaryText', 'background'],
  ['primaryText', 'surface'],
  ['primaryText', 'surface2'],
  ['onPrimary', 'primary'],
  ['danger', 'background'],
  ['danger', 'surface'],
];

describe('renk token’ları', () => {
  it.each(['light', 'dark'] as ColorScheme[])(
    '%s temada metin çiftleri AA kontrastını geçer',
    (scheme) => {
      for (const [fg, bg] of TEXT_PAIRS) {
        const ratio = contrastRatio(colors[scheme][fg], colors[scheme][bg]);
        expect({ pair: `${fg}/${bg}`, ok: ratio >= AA_TEXT }).toEqual({
          pair: `${fg}/${bg}`,
          ok: true,
        });
      }
    },
  );

  it('§10 marka değerleri korunur', () => {
    expect(colors.light.primary).toBe('#D81B60');
    expect(colors.dark.primary).toBe('#FF5C93');
    expect(colors.light.background).toBe('#FFF8FA');
    expect(colors.dark.background).toBe('#0F0A14');
  });

  it('iki temada aynı token anahtarları', () => {
    expect(Object.keys(colors.dark).sort()).toEqual(Object.keys(colors.light).sort());
  });
});

describe('tema tercihi', () => {
  it('sistem tercihi cihaz şemasını izler, açık/koyu sabitler', () => {
    expect(resolveScheme('system', 'dark')).toBe('dark');
    expect(resolveScheme('system', 'light')).toBe('light');
    expect(resolveScheme('system', null)).toBe('light');
    expect(resolveScheme('dark', 'light')).toBe('dark');
    expect(resolveScheme('light', 'dark')).toBe('light');
  });
});
