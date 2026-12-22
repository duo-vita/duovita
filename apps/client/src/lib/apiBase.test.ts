import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { resetApiBaseUrl, setApiBaseUrl, toAbsoluteUrl } from '@duovita/api-client';
import { resolveApiBaseUrl } from './apiBase';

describe('API base resolution', () => {
  it('keeps relative paths for web builds', () => {
    expect(resolveApiBaseUrl({ native: false })).toBe('');
    expect(resolveApiBaseUrl({ native: false, envBaseUrl: 'https://api.example.com/' })).toBe(
      'https://api.example.com'
    );
    // Web builds keep the dev/preview proxy behaviour: an explicit http base is passed through.
    expect(resolveApiBaseUrl({ native: false, envBaseUrl: 'http://127.0.0.1:8080/' })).toBe(
      'http://127.0.0.1:8080'
    );
    resetApiBaseUrl();
    setApiBaseUrl('');
    expect(toAbsoluteUrl('/api/worlds')).toBe('/api/worlds');
  });

  it('requires an absolute https base for native builds', () => {
    expect(() => resolveApiBaseUrl({ native: true })).toThrow(/absolute https:\/\/ URL/);
    expect(() => resolveApiBaseUrl({ native: true, envBaseUrl: '/api' })).toThrow(/absolute/);
    // Cleartext is rejected: the Android shell forbids it, so an http base could never work on a device.
    expect(() => resolveApiBaseUrl({ native: true, envBaseUrl: 'http://api.duovita.example/' })).toThrow(
      /https:\/\/ URL/
    );
  });

  it('uses the absolute base for native builds', () => {
    const base = resolveApiBaseUrl({ native: true, envBaseUrl: 'https://api.duovita.example/' });
    expect(base).toBe('https://api.duovita.example');
    setApiBaseUrl(base);
    expect(toAbsoluteUrl('/api/worlds')).toBe('https://api.duovita.example/api/worlds');
    expect(toAbsoluteUrl('/hubs/worlds')).toBe('https://api.duovita.example/hubs/worlds');
    resetApiBaseUrl();
  });

  it('keeps chapter, invitation and hub responses NetworkOnly', () => {
    const config = readFileSync(join(process.cwd(), 'vite.config.ts'), 'utf8');
    expect(config).toContain("url.pathname.startsWith('/api/')");
    expect(config).toContain("url.pathname.startsWith('/hubs/')");
    expect(config).toContain("handler: 'NetworkOnly'");
    expect(config).toContain("navigateFallbackDenylist: [/^\\/api\\//, /^\\/hubs\\//]");
    expect('/api/chapters/id').toMatch(/^\/api\//);
    expect('/api/pair-invitations/id/accept').toMatch(/^\/api\//);
  });
});
