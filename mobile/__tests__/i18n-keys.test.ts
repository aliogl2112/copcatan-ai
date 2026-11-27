/**
 * @jest-environment node
 */
import fs from 'node:fs';
import path from 'node:path';

import en from '../src/i18n/locales/en.json';
import tr from '../src/i18n/locales/tr.json';

type Tree = { [key: string]: string | Tree };

function flatten(tree: Tree, prefix = ''): Map<string, string> {
  const out = new Map<string, string>();
  for (const [key, value] of Object.entries(tree)) {
    const full = prefix ? `${prefix}.${key}` : key;
    if (typeof value === 'string') {
      out.set(full, value);
    } else {
      for (const [k, v] of flatten(value, full)) out.set(k, v);
    }
  }
  return out;
}

function sourceFiles(dir: string): string[] {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) return sourceFiles(full);
    return /\.(ts|tsx)$/.test(entry.name) ? [full] : [];
  });
}

const trKeys = flatten(tr);
const enKeys = flatten(en);
const placeholders = (s: string) => [...s.matchAll(/{{\s*(\w+)\s*}}/g)].map((m) => m[1]).sort();

// Şablonla üretilen anahtarlar (ör. `ageGate.${error}`): kaynakta parça olarak geçer.
const DYNAMIC_KEYS = ['ageGate.invalidDate', 'ageGate.futureDate'];

describe('çeviri anahtarları (§10)', () => {
  it('tr ve en aynı anahtar kümesine sahip', () => {
    expect([...enKeys.keys()].sort()).toEqual([...trKeys.keys()].sort());
  });

  it('boş metin yok, yer tutucular aynı', () => {
    for (const [key, value] of trKeys) {
      expect(value.trim()).not.toBe('');
      expect(enKeys.get(key)?.trim()).not.toBe('');
      expect(placeholders(enKeys.get(key) ?? '')).toEqual(placeholders(value));
    }
  });

  const sources = sourceFiles(path.join(__dirname, '..', 'src'))
    .map((f) => fs.readFileSync(f, 'utf8'))
    .join('\n');
  const used = new Set(
    [
      ...sources.matchAll(/['"`]((?:common|ageGate|ageLocked|signIn|home|settings)\.[\w.]+)['"`]/g),
    ].map((m) => m[1]),
  );

  it('kodda kullanılan her anahtar sözlükte var (eksik anahtar yok)', () => {
    const missing = [...used].filter((k) => k !== undefined && !trKeys.has(k));
    expect(missing).toEqual([]);
  });

  it('sözlükteki her anahtar kodda kullanılıyor (fazla anahtar yok)', () => {
    const unused = [...trKeys.keys()].filter((k) => !used.has(k) && !DYNAMIC_KEYS.includes(k));
    expect(unused).toEqual([]);
  });
});
