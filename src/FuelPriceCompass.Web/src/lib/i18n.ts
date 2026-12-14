import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import et from '@/locales/et.json';
import en from '@/locales/en.json';
import ru from '@/locales/ru.json';

export const SUPPORTED_LANGUAGES = ['et', 'en', 'ru'] as const;
export type SupportedLanguage = (typeof SUPPORTED_LANGUAGES)[number];

export const LANGUAGE_STORAGE_KEY = 'fpc.lang';

export function isSupportedLanguage(value: string | null | undefined): value is SupportedLanguage {
  return value === 'et' || value === 'en' || value === 'ru';
}

// Estonian is the default; the reader picks another language and the choice is not overridden by the browser.
function initialLanguage(): SupportedLanguage {
  try {
    const stored = localStorage.getItem(LANGUAGE_STORAGE_KEY);
    return isSupportedLanguage(stored) ? stored : 'et';
  } catch {
    return 'et';
  }
}

void i18n.use(initReactI18next).init({
  resources: {
    et: { translation: et },
    en: { translation: en },
    ru: { translation: ru },
  },
  lng: initialLanguage(),
  fallbackLng: 'et',
  interpolation: { escapeValue: false },
});

export function currentLanguage(): SupportedLanguage {
  return isSupportedLanguage(i18n.resolvedLanguage) ? i18n.resolvedLanguage : 'et';
}

export function changeLanguage(language: string): void {
  if (!isSupportedLanguage(language)) return;
  void i18n.changeLanguage(language);
  try {
    localStorage.setItem(LANGUAGE_STORAGE_KEY, language);
  } catch {
    // Storage can be unavailable (private mode); the in-memory choice still applies.
  }
}

function syncDocumentLanguage(): void {
  const language = currentLanguage();
  document.documentElement.lang = language;
}

i18n.on('initialized', syncDocumentLanguage);
i18n.on('languageChanged', syncDocumentLanguage);
syncDocumentLanguage();

export default i18n;
