#!/usr/bin/env node
// Yasaklı desen taraması (ADR-003). ESLint'in görmediği Kotlin/Java/XML dahil tüm kaynakta çalışır.
// Kullanım: node scripts/check-forbidden.mjs   (çıkış kodu 1 = ihlal var)
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

export const RULES = [
  {
    id: 'spinner',
    message: 'Spinner yasak. API beklerken Skeleton kullan (CLAUDE.md §3, ADR-003).',
    pattern:
      /\b(ActivityIndicator|ProgressBar(?:Android)?|CircularProgressIndicator|LinearProgressIndicator|ProgressDialog)\b/,
    appliesTo: (file) => file.startsWith('mobile/') && /\.(tsx?|jsx?|mjs|cjs|kt|kts|java|xml)$/.test(file),
    allow: ['mobile/eslint.config.js', 'mobile/__tests__/spinner-lint.test.ts'],
  },
  {
    id: 'accessibility-service',
    message: 'AccessibilityService kullanılamaz (CLAUDE.md §3, Google Play politikası).',
    pattern: /AccessibilityService|BIND_ACCESSIBILITY_SERVICE|android\.accessibilityservice/,
    appliesTo: (file) => !file.endsWith('.md') && !file.startsWith('docs/'),
    // Release manifest denetimi bu izni YASAKLAMAK için adını içerir (ADR-031).
    allow: ['mobile/scripts/check-release-manifest.mjs'],
  },
];

const SELF = ['scripts/check-forbidden.mjs', 'scripts/check-forbidden.test.mjs'];
const BINARY = /\.(png|jpe?g|webp|gif|ico|ttf|otf|jar|keystore|aab|apk)$/i;

/**
 * @param {string[]} files repo köküne göre, `/` ayraçlı yollar
 * @param {(file: string) => string} read dosya içeriği okuyucu
 * @returns {{ file: string, line: number, rule: string, message: string }[]}
 */
export function scan(files, read) {
  const violations = [];
  for (const file of files) {
    if (SELF.includes(file) || BINARY.test(file)) continue;
    const rules = RULES.filter((r) => r.appliesTo(file) && !r.allow.includes(file));
    if (rules.length === 0) continue;
    let content;
    try {
      content = read(file);
    } catch {
      continue; // silinmiş veya okunamayan dosya
    }
    const lines = content.split(/\r?\n/);
    lines.forEach((text, index) => {
      for (const rule of rules) {
        if (rule.pattern.test(text)) {
          violations.push({ file, line: index + 1, rule: rule.id, message: rule.message });
        }
      }
    });
  }
  return violations;
}

function listFiles() {
  const out = execFileSync('git', ['ls-files', '--cached', '--others', '--exclude-standard', '-z'], {
    encoding: 'utf8',
  });
  return out.split('\0').filter(Boolean);
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const violations = scan(listFiles(), (f) => readFileSync(f, 'utf8'));
  if (violations.length > 0) {
    for (const v of violations) console.error(`${v.file}:${v.line} [${v.rule}] ${v.message}`);
    console.error(`\n${violations.length} yasaklı desen bulundu.`);
    process.exit(1);
  }
  console.log('Yasaklı desen yok.');
}
