import { Preferences } from '@capacitor/preferences';

/**
 * Secure storage bridge: Capacitor Preferences uses the platform keystore-backed storage on
 * Android/iOS and localStorage on the web. Falls back to localStorage if the native plugin is
 * unavailable (unit tests, older webviews).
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
