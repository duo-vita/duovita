import { Preferences } from '@capacitor/preferences';

/**
 * Preference storage bridge: Capacitor Preferences uses UserDefaults (iOS) / SharedPreferences
 * (Android) and localStorage on the web. None of these are encrypted, so only UI preferences
 * (locale, theme) belong here — never tokens or personal data; the session is an HttpOnly cookie.
 * Falls back to localStorage if the native plugin is unavailable (unit tests, older webviews).
 */
export async function readStoredValue(key: string): Promise<string | null> {
  try {
    const { value } = await Preferences.get({ key });
    return value ?? null;
  } catch {
    try {
      return globalThis.localStorage?.getItem(key) ?? null;
    } catch {
      return null;
    }
  }
}

export async function writeStoredValue(key: string, value: string): Promise<void> {
  try {
    await Preferences.set({ key, value });
    return;
  } catch {
    try {
      globalThis.localStorage?.setItem(key, value);
    } catch {
      /* Storage may be disabled; preference simply will not persist. */
    }
  }
}
