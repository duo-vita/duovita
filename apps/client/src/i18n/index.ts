import i18n from 'i18next';
import ICU from 'i18next-icu';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';
import ru from './locales/ru.json';

export const SUPPORTED_LOCALES = ['ru', 'en'] as const;
export type Locale = (typeof SUPPORTED_LOCALES)[number];
export const DEFAULT_LOCALE: Locale = 'ru';

export const resources = {
  ru: { translation: ru },
  en: { translation: en }
} as const;

export async function initI18n(initialLocale: Locale = DEFAULT_LOCALE): Promise<typeof i18n> {
  if (i18n.isInitialized) {
    await i18n.changeLanguage(initialLocale);
    return i18n;
  }
  await i18n
    .use(ICU)
    .use(initReactI18next)
    .init({
      resources,
      lng: initialLocale,
      fallbackLng: DEFAULT_LOCALE,
      supportedLngs: [...SUPPORTED_LOCALES],
      interpolation: {
        // React escapes text nodes; ICU owns the message syntax.
        escapeValue: false
      },
      returnNull: false,
      returnEmptyString: false
    });
  return i18n;
}

export default i18n;
