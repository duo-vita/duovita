import { create } from 'zustand';
import i18n from '../i18n';
import { DEFAULT_LOCALE, type Locale } from '../i18n';

const LOCALE_KEY = 'duovita.admin.locale';

interface AdminPreferencesState {
  locale: Locale;
  setLocale: (locale: Locale) => Promise<void>;
  hydrate: () => Promise<void>;
}

function isLocale(value: string | null): value is Locale {
  return value === 'ru' || value === 'en';
}

function readStoredLocale(): string | null {
  try {
    return globalThis.localStorage?.getItem(LOCALE_KEY) ?? null;
  } catch {
    return null;
  }
}

export const useAdminPreferencesStore = create<AdminPreferencesState>()((set, get) => ({
  locale: DEFAULT_LOCALE,
  setLocale: async (locale) => {
    await i18n.changeLanguage(locale);
    if (typeof document !== 'undefined') document.documentElement.lang = locale;
    set({ locale });
    try {
      globalThis.localStorage?.setItem(LOCALE_KEY, locale);
    } catch {
      /* Preferences simply will not persist. */
    }
  },
  hydrate: async () => {
    const stored = readStoredLocale();
    if (isLocale(stored) && stored !== get().locale) {
      await get().setLocale(stored);
    }
  }
}));
