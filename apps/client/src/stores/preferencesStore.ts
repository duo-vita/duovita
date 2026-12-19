import { create } from 'zustand';
import i18n from '../i18n';
import { DEFAULT_LOCALE, type Locale } from '../i18n';
import { readStoredValue, writeStoredValue } from '../lib/storage';

const LOCALE_KEY = 'duovita.locale';
const THEME_KEY = 'duovita.theme';

export type Theme = 'light' | 'dark';

interface PreferencesState {
  locale: Locale;
  theme: Theme;
  setLocale: (locale: Locale) => Promise<void>;
  setTheme: (theme: Theme) => Promise<void>;
  hydrate: () => Promise<void>;
}

function applyTheme(theme: Theme): void {
  if (typeof document !== 'undefined') {
    document.documentElement.dataset['theme'] = theme;
  }
}

function isLocale(value: string | null): value is Locale {
  return value === 'ru' || value === 'en';
}

export const usePreferencesStore = create<PreferencesState>()((set, get) => ({
  locale: DEFAULT_LOCALE,
  theme: 'light',
  setLocale: async (locale) => {
    await i18n.changeLanguage(locale);
    if (typeof document !== 'undefined') {
      document.documentElement.lang = locale;
    }
    set({ locale });
    await writeStoredValue(LOCALE_KEY, locale);
  },
  setTheme: async (theme) => {
    applyTheme(theme);
    set({ theme });
    await writeStoredValue(THEME_KEY, theme);
  },
  hydrate: async () => {
    const [storedLocale, storedTheme] = await Promise.all([
      readStoredValue(LOCALE_KEY),
      readStoredValue(THEME_KEY)
    ]);
    if (isLocale(storedLocale) && storedLocale !== get().locale) {
      await get().setLocale(storedLocale);
    }
    if (storedTheme === 'light' || storedTheme === 'dark') {
      await get().setTheme(storedTheme);
    } else {
      applyTheme(get().theme);
    }
  }
}));
