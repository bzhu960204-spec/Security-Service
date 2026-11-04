import js from '@eslint/js';
import prettier from 'eslint-config-prettier';
import reactHooks from 'eslint-plugin-react-hooks';
import reactRefresh from 'eslint-plugin-react-refresh';
import { defineConfig, globalIgnores } from 'eslint/config';
import globals from 'globals';
import tseslint from 'typescript-eslint';

export default defineConfig([
  globalIgnores(['dist', 'src/api/contracts.gen.ts']),
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommended,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
      prettier,
    ],
    languageOptions: {
      ecmaVersion: 2023,
      globals: globals.browser,
    },
    rules: {
      '@typescript-eslint/no-explicit-any': 'error',
      // 只有 api/bridgeClient.ts 和 api/index.ts 可以访问 window.chrome（ADR-0008 §2）
      'no-restricted-syntax': [
        'error',
        {
          selector:
            "MemberExpression[property.name='chrome'][object.name=/^(window|globalThis|self)$/]",
          message: '只有 src/api/bridgeClient.ts 和 src/api/index.ts 可以访问 window.chrome。',
        },
      ],
    },
  },
  {
    files: ['src/api/bridgeClient.ts', 'src/api/index.ts'],
    rules: { 'no-restricted-syntax': 'off' },
  },
]);
