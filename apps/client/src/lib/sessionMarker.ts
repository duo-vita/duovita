/**
 * Tab-scoped, non-sensitive marker: "this tab has seen an authenticated session".
 *
 * React Query only remembers the session for the lifetime of the page. After a full reload with an
 * expired cookie there is no cached response left to compare against, so the sign-in page could not
 * tell an ended session from a first-time visitor. This flag survives reloads within the tab (and
 * only there: no cross-tab or cross-browser persistence) and never stores user data — just the fact
 * that a session existed. It is cleared on explicit sign-out and once the expired notice was shown.
 */
const KEY = 'duovita.session.seen';

function storage(): Storage | null {
  try {
    return globalThis.sessionStorage ?? null;
  } catch {
    return null;
  }
}

/** Records that the server confirmed an authenticated session in this tab. */
export function markSessionSeen(): void {
  try {
    storage()?.setItem(KEY, '1');
  } catch {
    /* Storage may be disabled; the marker simply will not persist. */
  }
}

/** True when this tab has seen an authenticated session and it was not signed out explicitly. */
export function hasSeenSession(): boolean {
  try {
    return storage()?.getItem(KEY) === '1';
  } catch {
    return false;
  }
}

/** Drops the marker (explicit sign-out, or the expired notice has been delivered). */
export function clearSessionMarker(): void {
  try {
    storage()?.removeItem(KEY);
  } catch {
    /* Storage may be disabled; nothing to clear. */
  }
}
