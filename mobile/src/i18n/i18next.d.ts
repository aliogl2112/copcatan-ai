import 'i18next';

import type tr from './locales/tr.json';

// Tipli çeviri anahtarları (§10): olmayan anahtar typecheck'te hata verir. Kaynak dil tr.
declare module 'i18next' {
  interface CustomTypeOptions {
    defaultNS: 'translation';
    resources: { translation: typeof tr };
    returnNull: false;
  }
}
