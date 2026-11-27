/**
 * @jest-environment node
 */
import fs from 'node:fs';
import path from 'node:path';

import {
  OUTPUTS,
  renderKotlinTokens,
  renderStringsXml,
  toAndroidName,
  toAndroidString,
} from '../scripts/nativeResources';
import en from '../src/i18n/locales/en.json';
import tr from '../src/i18n/locales/tr.json';
import * as tokens from '../src/theme/tokens';

const read = (file: string) =>
  fs.readFileSync(path.join(__dirname, '..', file), 'utf8').replace(/\r\n/g, '\n');

describe('native overlay kaynakları tek kaynaktan üretilir (§10, ADR-029)', () => {
  it('strings.xml ve OverlayTokens.kt güncel (değiştiyse: npm run generate:native)', () => {
    expect(read(OUTPUTS.stringsDefault)).toBe(renderStringsXml(en));
    expect(read(OUTPUTS.stringsTr)).toBe(renderStringsXml(tr));
    expect(read(OUTPUTS.kotlinTokens)).toBe(renderKotlinTokens(tokens));
  });

  it('anahtar adları Android kaynak adına çevrilir', () => {
    expect(toAndroidName('overlay.errors.moreFlirty')).toBe('overlay_errors_more_flirty');
    expect(toAndroidName('common.retry')).toBe('common_retry');
  });

  it('metin kaçırılır, yer tutucular konumsal biçime çevrilir', () => {
    expect(toAndroidString(String.raw`it's <b>"x"</b> & y`)).toBe(
      String.raw`it\'s &lt;b&gt;\"x\"&lt;/b&gt; &amp; y`,
    );
    expect(toAndroidString('{{a}} ve {{b}}, yine {{a}} %50')).toBe('%1$s ve %2$s, yine %1$s %%50');
    expect(toAndroidString('@ad')).toBe(String.raw`\@ad`);
    expect(toAndroidString('%100')).toBe('%100');
  });

  it('her renk token’ı Kotlin’e iki temada da aktarılır', () => {
    const kotlin = renderKotlinTokens(tokens);
    for (const [name, hex] of Object.entries(tokens.colors.dark)) {
      expect(kotlin).toContain(`${name} = Color(0xFF${hex.slice(1).toUpperCase()})`);
    }
  });
});
