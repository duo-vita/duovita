/**
 * Custom Orval mutator (fetch based). Every generated function calls `request<T>(url, init)`
 * and receives the Orval response envelope (`{ data, status, headers }`) typed as `T`.
 *
 * - Sends cookies (`credentials: 'include'`) for the HttpOnly `duovita.auth` session.
 * - Parses RFC 7807 `application/problem+json` into `ApiError`.
 * - Resolves relative contract paths against the configured base URL. The base stays empty
 *   (relative) on the web and must be absolute for Capacitor builds, which load the app from
 *   `https://localhost` and would otherwise hit the native shell instead of the backend.
 * - Never caches responses; the service worker treats /api and /hubs as NetworkOnly.
 */
import type { ProblemDetails } from './generated/model';

export type { ProblemDetails };

let apiBaseUrl = '';

/** Normalizes a base URL: trims whitespace and trailing slashes; empty means "relative". */
export function normalizeBaseUrl(baseUrl: string): string {
  return baseUrl.trim().replace(/\/+$/, '');
}

/** Sets the absolute base used for every relative contract path (native shells). */
export function setApiBaseUrl(baseUrl: string): void {
  apiBaseUrl = normalizeBaseUrl(baseUrl);
}

export function getApiBaseUrl(): string {
  return apiBaseUrl;
}

/** Test helper: restores the default relative base. */
export function resetApiBaseUrl(): void {
  apiBaseUrl = '';
}

/** Resolves a contract path against the configured base; absolute URLs pass through. */
export function toAbsoluteUrl(path: string): string {
  if (/^https?:\/\//i.test(path)) return path;
  return `${apiBaseUrl}${path.startsWith('/') ? path : `/${path}`}`;
}

/** Error thrown by the generated client; keeps the HTTP status for UI mapping. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails | null;

  constructor(status: number, problem: ProblemDetails | null) {
	super(problem?.detail ?? problem?.title ?? `HTTP ${status}`);
	this.name = 'ApiError';
	this.status = status;
	this.problem = problem;
  }
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError;
}

/** Narrows the Orval response envelope to the success payload after a non-2xx has thrown. */
export function unwrapData<T>(response: { data: unknown }): T {
  return response.data as T;
}

function asProblem(payload: unknown, response: Response, text: string): ProblemDetails | null {
  if (payload && typeof payload === 'object' && ('title' in payload || 'status' in payload || 'detail' in payload)) {
	return payload as ProblemDetails;
  }
  return text
	? { title: response.statusText || 'HTTP error', status: response.status, detail: text }
	: null;
}

export async function request<T>(url: string, init: RequestInit = {}): Promise<T> {
  const response = await fetch(toAbsoluteUrl(url), {
	...init,
	credentials: 'include'
  });

  if (response.status === 204 || response.status === 304) {
	return { data: undefined, status: response.status, headers: response.headers } as T;
  }

  const text = await response.text();
  let payload: unknown = undefined;
  if (text) {
	try {
	  payload = JSON.parse(text);
	} catch {
	  payload = text;
	}
  }

  if (!response.ok) {
	throw new ApiError(response.status, asProblem(payload, response, text));
  }

  return { data: payload, status: response.status, headers: response.headers } as T;
}
