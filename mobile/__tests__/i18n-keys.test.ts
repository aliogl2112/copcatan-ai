/**
 * @jest-environment node
 */
import fs from 'node:fs';
import path from 'node:path';

import { NATIVE_NAMESPACES, toAndroidName } from '../scripts/nativeResources';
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

function sourceFiles(dir: string, pattern = /\.(ts|tsx)$/): string[] {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) return entry.name === 'build' ? [] : sourceFiles(full, pattern);
    return pattern.test(entry.name) ? [full] : [];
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
      ...sources.matchAll(
        /['"`]((?:common|ageGate|ageLocked|signIn|home|settings|consent|store|credits|privacy|tour)\.[\w.]+)['"`]/g,
      ),
    ].map((m) => m[1]),
  );

  // Overlay metinleri native'de `R.string.<ad>` ile kullanılır (strings.xml bu JSON'dan üretilir, ADR-029).
  const kotlinDir = path.join(__dirname, '..', 'modules', 'overlay', 'android', 'src');
  const kotlin = sourceFiles(kotlinDir, /\.kt$/)
    .map((f) => fs.readFileSync(f, 'utf8'))
    .join('\n');
  const nativeUsed = new Set([...kotlin.matchAll(/R\.string\.(\w+)/g)].map((m) => m[1]));
  for (const key of trKeys.keys()) {
    const isNative = NATIVE_NAMESPACES.some((ns) => key.startsWith(`${ns}.`));
    if (isNative && nativeUsed.has(toAndroidName(key))) used.add(key);
  }

  it('Kotlin içinde kullanılan her R.string sözlükte var', () => {
    const names = new Set([...trKeys.keys()].map(toAndroidName));
    expect([...nativeUsed].filter((n) => n !== undefined && !names.has(n))).toEqual([]);
  });

  it('kodda kullanılan her anahtar sözlükte var (eksik anahtar yok)', () => {
    const missing = [...used].filter((k) => k !== undefined && !trKeys.has(k));
    expect(missing).toEqual([]);
  });

  it('sözlükteki her anahtar kodda kullanılıyor (fazla anahtar yok)', () => {
    const unused = [...trKeys.keys()].filter((k) => !used.has(k) && !DYNAMIC_KEYS.includes(k));
    expect(unused).toEqual([]);
  });
});
