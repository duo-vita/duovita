import { isApiError, type ProblemDetails } from '@duovita/api-client';

export { isApiError, type ProblemDetails };

export function errorMessageKey(error: unknown): string {
  if (isApiError(error)) {
	switch (error.status) {
	  case 401:
		return 'errors.unauthorized';
	  case 403:
		return 'errors.forbidden';
	  case 404:
		return 'errors.notFound';
	  default:
		return 'errors.title';
	}
  }
  return 'errors.network';
}

/** Raw server detail or message: technical only, never shown as the primary localized copy. */
export function errorDetail(error: unknown): string | null {
  if (isApiError(error)) return error.problem?.detail ?? error.message;
  if (error instanceof Error && error.message) return error.message;
  return null;
}

export function errorTraceId(error: unknown): string | null {
  return isApiError(error) ? (error.problem?.traceId ?? null) : null;
}
