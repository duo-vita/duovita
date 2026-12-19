import { ApiError, isApiError, type ProblemDetails } from '@duovita/api-client';

export { ApiError, isApiError, type ProblemDetails };

/** Maps a thrown error to a stable i18n key owned by the app. */
export function errorMessageKey(error: unknown): string {
  if (isApiError(error)) {
    switch (error.status) {
      case 401:
        return 'errors.unauthorized';
      case 403:
        return 'errors.forbidden';
      case 404:
        return 'errors.notFound';
      case 409:
        return 'errors.conflict';
      case 400:
        return 'errors.badRequest';
      default:
        return 'errors.title';
    }
  }
  return 'errors.network';
}

/** Human-readable detail for the error block; null when the server sent nothing. */
export function errorDetail(error: unknown): string | null {
  if (isApiError(error)) return error.problem?.detail ?? error.message;
  if (error instanceof Error && error.message) return error.message;
  return null;
}