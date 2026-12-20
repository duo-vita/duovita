import { describe, expect, it } from 'vitest';
import { ApiError } from '@duovita/api-client';
import { errorDetail, errorMessageKey, isApiError } from './problem';

describe('problem helpers', () => {
  it('maps contract statuses to stable i18n keys', () => {
    expect(errorMessageKey(new ApiError(401, null))).toBe('errors.unauthorized');
    expect(errorMessageKey(new ApiError(403, null))).toBe('errors.forbidden');
    expect(errorMessageKey(new ApiError(404, null))).toBe('errors.notFound');
    expect(errorMessageKey(new ApiError(409, null))).toBe('errors.conflict');
    expect(errorMessageKey(new ApiError(400, null))).toBe('errors.badRequest');
    expect(errorMessageKey(new ApiError(500, null))).toBe('errors.title');
    expect(errorMessageKey(new TypeError('Failed to fetch'))).toBe('errors.network');
  });

  it('prefers the RFC 7807 detail for display', () => {
    const error = new ApiError(409, { title: 'Conflict', status: 409, detail: 'Already confirmed.' });
    expect(errorDetail(error)).toBe('Already confirmed.');
    expect(isApiError(error)).toBe(true);
    expect(isApiError(new Error('nope'))).toBe(false);
  });
});
