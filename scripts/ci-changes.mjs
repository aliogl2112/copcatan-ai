// CI yol filtresi: değişen dosya listesini (stdin, satır başına bir yol) iş bayraklarına çevirir.
// Kullanım: node scripts/ci-changes.mjs <ci|security> [--all] < files.txt  ->  "anahtar=true|false" satırları
// Ek action yok (dorny/paths-filter yerine). Liste hesaplanamazsa iş akışı --all verir: her şey koşar (güvenli yön).
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const WORKFLOWS = /^\.github\/workflows\//;
const under = (...prefixes) => (f) => prefixes.some((p) => f.startsWith(p));
const PACKAGE_MANIFEST = /(^|\/)package(-lock)?\.json$/;

export const FILTERS = {
  ci: {
    backend: under('backend/', 'prompts/'),
    mobile: (f) => f.startsWith('mobile/') || f === '.nvmrc',
    android: (f) => f.startsWith('mobile/') || f === '.nvmrc',
    infra: under('infra/'),
  },
  security: {
    // API imajı prompt paketini içerir (ADR-018), DAST betikleri infra/ altındadır.
    heavy: under('backend/', 'infra/', 'prompts/'),
    npm: (f) => f.startsWith('mobile/') || PACKAGE_MANIFEST.test(f) || f === '.nvmrc',
    nuget: under('backend/'),
  },
};

export function classify(kind, files, all = false) {
  const filters = FILTERS[kind];
  if (!filters) throw new Error(`Bilinmeyen tür: ${kind}`);
  const list = files.map((f) => f.trim()).filter(Boolean);
  const everything = all || list.some((f) => WORKFLOWS.test(f));
  return Object.fromEntries(
    Object.entries(filters).map(([key, match]) => [key, everything || list.some(match)]),
  );
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const [kind, flag] = process.argv.slice(2);
  const all = flag === '--all';
  const files = all ? [] : readFileSync(0, 'utf8').split('\n');
  for (const [key, value] of Object.entries(classify(kind, files, all))) {
    console.log(`${key}=${value}`);
  }
}
