import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { classify } from './ci-changes.mjs';

test('ci: backend ve prompt değişikliği yalnızca backend işini açar', () => {
  assert.deepEqual(classify('ci', ['backend/src/Api/Program.cs', 'prompts/tr/x.md']), {
    backend: true,
    mobile: false,
    android: false,
    infra: false,
  });
});

test('ci: mobil değişiklik mobil ve Android işlerini açar', () => {
  const r = classify('ci', ['mobile/src/App.tsx']);
  assert.equal(r.mobile, true);
  assert.equal(r.android, true);
  assert.equal(r.backend, false);
});

test('ci: yalnızca docs değişince hiçbir ağır iş koşmaz', () => {
  assert.deepEqual(Object.values(classify('ci', ['docs/PROGRESS.md', 'README.md'])), [
    false,
    false,
    false,
    false,
  ]);
});

test('iş akışı dosyası veya --all her şeyi açar', () => {
  for (const kind of ['ci', 'security']) {
    assert.ok(Object.values(classify(kind, ['.github/workflows/ci.yml'])).every(Boolean));
    assert.ok(Object.values(classify(kind, [], true)).every(Boolean));
  }
});

test('security: ağır işler backend/infra/prompts ile, npm ve NuGet kendi yollarıyla', () => {
  assert.deepEqual(classify('security', ['infra/dast/start-api.sh']), {
    heavy: true,
    npm: false,
    nuget: false,
  });
  assert.deepEqual(classify('security', ['package-lock.json']), {
    heavy: false,
    npm: true,
    nuget: false,
  });
  assert.deepEqual(classify('security', ['backend/Directory.Packages.props']), {
    heavy: true,
    npm: false,
    nuget: true,
  });
  assert.equal(classify('security', ['mobile/package.json']).heavy, false);
});

test('iş akışları changes çıktısına bağlı işleri başarısızlıkta da koşturur', () => {
  for (const wf of ['ci', 'security']) {
    const text = readFileSync(new URL(`../.github/workflows/${wf}.yml`, import.meta.url), 'utf8');
    const ifs = text.match(/needs\.changes\.outputs\.\w+/g) ?? [];
    assert.ok(ifs.length > 0, `${wf}: changes çıktısı kullanılmıyor`);
    const guarded = text.match(/needs\.changes\.result != 'success' \|\| needs\.changes\.outputs/g) ?? [];
    assert.equal(guarded.length, ifs.length, `${wf}: her filtreli iş changes hatasında koşmalı`);
  }
});
