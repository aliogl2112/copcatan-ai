#!/usr/bin/env node
// Native overlay kaynaklarını üretir (ADR-029). Kullanım: npm run generate:native
// Node 24 tip ayıklamasıyla .ts dosyalarını doğrudan içe aktarır; çıktı Jest tazelik testinde doğrulanır.
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import * as tokens from '../src/theme/tokens.ts';
import { OUTPUTS, renderKotlinTokens, renderStringsXml } from './nativeResources.ts';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const readLocale = (lang) =>
  JSON.parse(readFileSync(join(root, 'src/i18n/locales', `${lang}.json`), 'utf8'));

const outputs = {
  [OUTPUTS.stringsDefault]: renderStringsXml(readLocale('en')),
  [OUTPUTS.stringsTr]: renderStringsXml(readLocale('tr')),
  [OUTPUTS.kotlinTokens]: renderKotlinTokens(tokens),
};

for (const [file, content] of Object.entries(outputs)) {
  const target = join(root, file);
  mkdirSync(dirname(target), { recursive: true });
  writeFileSync(target, content);
  process.stdout.write(`yazıldı: ${file}
`);
}
