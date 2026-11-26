/**
 * @jest-environment node
 */
import path from 'node:path';
import { ESLint } from 'eslint';

// Jest VM'i dinamik import desteklemediği için config dosya araması kapatılıp doğrudan verilir.
// eslint-disable-next-line @typescript-eslint/no-require-imports
const config = require('../eslint.config.js') as ESLint.Options['overrideConfig'];

const SPINNER_MESSAGE = 'Spinner yasak';
const root = path.join(__dirname, '..');
const fixturePath = path.join(root, 'src', '__lint_fixture__.tsx');

async function lint(code: string): Promise<string[]> {
  const eslint = new ESLint({ cwd: root, overrideConfigFile: true, overrideConfig: config });
  const [result] = await eslint.lintText(code, { filePath: fixturePath });
  return (result?.messages ?? []).map((m) => m.message);
}

describe('spinner yasağı (ADR-003)', () => {
  it.each([
    ["import { ActivityIndicator } from 'react-native';\nexport const x = ActivityIndicator;\n"],
    ["import { ProgressBarAndroid } from 'react-native';\nexport const x = ProgressBarAndroid;\n"],
    ["import * as RN from 'react-native';\nexport const x = <RN.ActivityIndicator />;\n"],
    ["import * as RN from 'react-native';\nexport const x = RN.ActivityIndicator;\n"],
    [
      "import { ActivityIndicator } from 'react-native-paper';\nexport const x = <ActivityIndicator />;\n",
    ],
    [
      "import CircularProgressIndicator from './CircularProgressIndicator';\nexport const x = <CircularProgressIndicator />;\n",
    ],
  ])('yakalar: %s', async (code) => {
    const messages = await lint(code);
    expect(messages.some((m) => m.includes(SPINNER_MESSAGE))).toBe(true);
  });

  it('Skeleton benzeri normal bileşenlere izin verir', async () => {
    const code = "import { View } from 'react-native';\nexport const x = <View />;\n";
    const messages = await lint(code);
    expect(messages.filter((m) => m.includes(SPINNER_MESSAGE))).toEqual([]);
  });
});
