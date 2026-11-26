import { test } from 'node:test';
import assert from 'node:assert/strict';
import { scan } from './check-forbidden.mjs';

const run = (files) => scan(Object.keys(files), (f) => files[f]);

test('mobil TSX içinde spinner yakalanır', () => {
  const v = run({ 'mobile/src/A.tsx': "import { ActivityIndicator } from 'react-native';" });
  assert.equal(v.length, 1);
  assert.equal(v[0].rule, 'spinner');
  assert.equal(v[0].line, 1);
});

test('Kotlin ve XML içinde spinner yakalanır', () => {
  const v = run({
    'mobile/modules/capture/android/src/Panel.kt': 'val p = CircularProgressIndicator(ctx)',
    'mobile/modules/capture/android/res/layout/panel.xml': '<ProgressBar android:id="@+id/p" />',
  });
  assert.deepEqual(
    v.map((x) => x.rule),
    ['spinner', 'spinner'],
  );
});

test('mobil dışındaki spinner adı ve allowlist yok sayılır', () => {
  const v = run({
    'backend/src/Foo.cs': '// ProgressBar',
    'mobile/eslint.config.js': "'ActivityIndicator'",
  });
  assert.equal(v.length, 0);
});

test('AccessibilityService her yerde yakalanır, dokümanda değil', () => {
  const v = run({
    'mobile/plugins/withX.js': '<service android:permission="android.permission.BIND_ACCESSIBILITY_SERVICE"/>',
    'backend/src/X.cs': 'var s = "AccessibilityService";',
    'docs/PRODUCT_PROMPT.md': 'AccessibilityService kullanma',
  });
  assert.equal(v.length, 2);
  assert.ok(v.every((x) => x.rule === 'accessibility-service'));
});

test('temiz dosya ihlal üretmez', () => {
  assert.equal(run({ 'mobile/App.tsx': "import { View } from 'react-native';" }).length, 0);
});
