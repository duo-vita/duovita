import { create } from 'zustand';
import i18n from '../i18n';
import { DEFAULT_LOCALE, type Locale } from '../i18n';

const LOCALE_KEY = 'duovita.admin.locale';
export const ADMIN_THEME_KEY = 'duovita.admin.theme';

export type Theme = 'light' | 'dark';

export interface AdminPreferencesState {
  locale: Locale;
  theme: Theme;
  setLocale: (locale: Locale) => Promise<void>;
  setTheme: (theme: Theme) => Promise<void>;
  hydrate: () => Promise<void>;
}

function isLocale(value: string | null): value is Locale {
  return value === 'ru' || value === 'en';
}

function isTheme(value: string | null): value is Theme {
  return value === 'light' || value === 'dark';
}

function readStored(key: string): string | null {
  try {
	return globalThis.localStorage?.getItem(key) ?? null;
  } catch {
	return null;
  }
}

function writeStored(key: string, value: string): void {
  try {
	globalThis.localStorage?.setItem(key, value);
  } catch {
	/* Preferences simply will not persist. */
  }
}

/** Applies the theme attribute the static index.html bootstrap also sets (avoids a theme flash). */
export function applyTheme(theme: Theme): void {
  if (typeof document !== 'undefined') document.documentElement.setAttribute('data-theme', theme);
}

export const useAdminPreferencesStore = create<AdminPreferencesState>()((set, get) => ({
  locale: DEFAULT_LOCALE,
  theme: 'light',
  setLocale: async (locale) => {
	await i18n.changeLanguage(locale);
	if (typeof document !== 'undefined') document.documentElement.lang = locale;
	set({ locale });
	writeStored(LOCALE_KEY, locale);
  },
  setTheme: async (theme) => {
	applyTheme(theme);
	set({ theme });
	writeStored(ADMIN_THEME_KEY, theme);
  },
  hydrate: async () => {
	const storedLocale = readStored(LOCALE_KEY);
	if (isLocale(storedLocale) && storedLocale !== get().locale) {
	  await get().setLocale(storedLocale);
	}
	const storedTheme = readStored(ADMIN_THEME_KEY);
	if (isTheme(storedTheme) && storedTheme !== get().theme) {
	  await get().setTheme(storedTheme);
	} else if (isTheme(storedTheme)) {
	  applyTheme(storedTheme);
	}
  }
}));
