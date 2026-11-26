// ESLint flat config. Spinner yasağı: CLAUDE.md §3 ve ADR-003.
const { defineConfig } = require('eslint/config');
const expoConfig = require('eslint-config-expo/flat');
const prettierRecommended = require('eslint-plugin-prettier/recommended');

const SPINNER_MESSAGE = 'Spinner yasak. API beklerken Skeleton kullan (ADR-003).';

/** Yasaklı yükleme göstergeleri. scripts/check-forbidden.mjs ile aynı liste. */
const FORBIDDEN_SPINNERS = [
  'ActivityIndicator',
  'ProgressBar',
  'ProgressBarAndroid',
  'CircularProgressIndicator',
];

const spinnerRules = {
  'no-restricted-imports': [
    'error',
    {
      paths: [
        {
          name: 'react-native',
          importNames: ['ActivityIndicator', 'ProgressBarAndroid'],
          message: SPINNER_MESSAGE,
        },
      ],
      patterns: [
        {
          group: ['**/ActivityIndicator', '**/ActivityIndicator/**', '**/ProgressBar*'],
          message: SPINNER_MESSAGE,
        },
      ],
    },
  ],
  'no-restricted-syntax': [
    'error',
    {
      selector: `JSXOpeningElement[name.name=/^(${FORBIDDEN_SPINNERS.join('|')})$/]`,
      message: SPINNER_MESSAGE,
    },
    {
      selector: `JSXOpeningElement[name.property.name=/^(${FORBIDDEN_SPINNERS.join('|')})$/]`,
      message: SPINNER_MESSAGE,
    },
    {
      selector: `MemberExpression[property.name=/^(${FORBIDDEN_SPINNERS.join('|')})$/]`,
      message: SPINNER_MESSAGE,
    },
  ],
};

module.exports = defineConfig([
  expoConfig,
  prettierRecommended,
  {
    ignores: ['node_modules/**', 'dist/**', '.expo/**', 'android/**', 'ios/**', 'coverage/**'],
  },
  {
    rules: {
      ...spinnerRules,
      'no-console': ['error', { allow: ['warn', 'error'] }],
    },
  },
  {
    files: ['**/*.ts', '**/*.tsx'],
    rules: {
      '@typescript-eslint/no-explicit-any': 'error',
    },
  },
]);
