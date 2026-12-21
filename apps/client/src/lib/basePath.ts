/**
 * Build-time helper for `vite.config.ts`; it is not part of the runtime bundle.
 *
 * Turns the `VITE_BASE_PATH` environment variable into a Vite `base`. The default build
 * (variable unset or blank) keeps `/`. Any other value becomes an absolute path that starts and
 * ends with `/`: `/app`, `app/` and `/app/` all mean `/app/`. Full URLs and relative (`./`) bases
 * are rejected instead of producing a build that the router or the service worker cannot serve.
 */
export const DEFAULT_BASE_PATH = '/';

export function normalizeBasePath(raw: string | undefined): string {
  const value = (raw ?? '').trim().replace(/\\/g, '/');
  if (!value || value === DEFAULT_BASE_PATH) return DEFAULT_BASE_PATH;
  // A scheme (`https://...`) or a protocol-relative URL (`//host/...`); bare slashes (`///`) are a path.
  if (/^[a-z][a-z\d+.-]*:/i.test(value) || /^\/\/[^/]/.test(value)) {
    throw new Error(`VITE_BASE_PATH must be an absolute path such as "/app/", not a URL: "${raw}".`);
  }
  if (value.startsWith('.')) {
    throw new Error(
      `VITE_BASE_PATH must be an absolute path such as "/app/", not a relative path: "${raw}".`
    );
  }
  if (/[?#]/.test(value)) {
    throw new Error(`VITE_BASE_PATH must not contain a query or a fragment: "${raw}".`);
  }
  const segments = value.split('/').filter(Boolean);
  // Dot segments and whitespace or control characters cannot be a stable deployment path.
  const unstable = (segment: string) =>
    segment === '.' ||
    segment === '..' ||
    /\s/.test(segment) ||
    [...segment].some((char) => char.charCodeAt(0) < 0x20 || char.charCodeAt(0) === 0x7f);
  if (segments.some(unstable)) {
    throw new Error(`VITE_BASE_PATH must not contain "." or ".." segments or whitespace: "${raw}".`);
  }
  // Only slashes (`///`, `////`) mean the root, like in a browser.
  return segments.length ? `${DEFAULT_BASE_PATH}${segments.join('/')}/` : DEFAULT_BASE_PATH;
}
