import { Capacitor } from '@capacitor/core';
import { setApiBaseUrl } from '@duovita/api-client';

export interface ApiBaseOptions {
  native: boolean;
  envBaseUrl?: string;
}

/**
 * Web builds keep relative contract paths (`/api`, `/hubs`).
 * Native builds load the app from `https://localhost`, so they require an absolute base
 * (VITE_API_BASE_URL at build time) or every request would hit the native shell.
 */
export function resolveApiBaseUrl({ native, envBaseUrl }: ApiBaseOptions): string {
  const base = (envBaseUrl ?? '').trim().replace(/\/+$/, '');
  if (native && !/^https?:\/\//i.test(base)) {
    throw new Error('VITE_API_BASE_URL must be an absolute http(s) URL for native builds.');
  }
  return base;
}

export function configureApiBase(): void {
  const native = Capacitor.isNativePlatform();
  try {
    setApiBaseUrl(
      resolveApiBaseUrl({
        native,
        envBaseUrl: import.meta.env.VITE_API_BASE_URL as string | undefined
      })
    );
  } catch (error) {
    // Never fail the whole shell: the app still renders and shows a clear network error state.
    console.error('[DuoVita]', error instanceof Error ? error.message : error);
    setApiBaseUrl('');
  }
}
