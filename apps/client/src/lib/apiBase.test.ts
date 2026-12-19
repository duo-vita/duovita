import { describe, expect, it } from 'vitest';
import { resetApiBaseUrl, setApiBaseUrl, toAbsoluteUrl } from '@duovita/api-client';
import { resolveApiBaseUrl } from './apiBase';

describe('API base resolution', () => {
  it('keeps relative paths for web builds', () => {
    expect(resolveApiBaseUrl({ native: false })).toBe('');
    expect(resolveApiBaseUrl({ native: false, envBaseUrl: 'https://api.example.com/' })).toBe(
      'https://api.example.com'
    );
    resetApiBaseUrl();
    setApiBaseUrl('');
    expect(toAbsoluteUrl('/api/worlds')).toBe('/api/worlds');
  });

  it('requires an absolute base for native builds', () => {
    expect(() => resolveApiBaseUrl({ native: true })).toThrow(/absolute http\(s\) URL/);
    expect(() => resolveApiBaseUrl({ native: true, envBaseUrl: '/api' })).toThrow(/absolute/);
  });

  it('uses the absolute base for native builds', () => {
    const base = resolveApiBaseUrl({ native: true, envBaseUrl: 'https://api.duovita.example/' });
    expect(base).toBe('https://api.duovita.example');
    setApiBaseUrl(base);
    expect(toAbsoluteUrl('/api/worlds')).toBe('https://api.duovita.example/api/worlds');
    expect(toAbsoluteUrl('/hubs/worlds')).toBe('https://api.duovita.example/hubs/worlds');
    resetApiBaseUrl();
  });
});
