import { describe, expect, it } from 'vitest';
import { DEFAULT_BASE_PATH, normalizeBasePath } from './basePath';

describe('deployment base path', () => {
  it('keeps the default root base when VITE_BASE_PATH is unset or blank', () => {
    expect(DEFAULT_BASE_PATH).toBe('/');
    expect(normalizeBasePath(undefined)).toBe('/');
    expect(normalizeBasePath('')).toBe('/');
    expect(normalizeBasePath('   ')).toBe('/');
    expect(normalizeBasePath('/')).toBe('/');
  });

  it('normalises any spelling of the stand base to a path that starts and ends with a slash', () => {
    expect(normalizeBasePath('/app/')).toBe('/app/');
    expect(normalizeBasePath('/app')).toBe('/app/');
    expect(normalizeBasePath('app')).toBe('/app/');
    expect(normalizeBasePath('app/')).toBe('/app/');
    expect(normalizeBasePath('  /app/  ')).toBe('/app/');
    expect(normalizeBasePath('\\app\\')).toBe('/app/');
    expect(normalizeBasePath('/a//b/')).toBe('/a/b/');
    expect(normalizeBasePath('///')).toBe('/');
  });

  it('rejects values that cannot be served as a router-driven SPA', () => {
    expect(() => normalizeBasePath('https://cdn.example.com/app/')).toThrow(/VITE_BASE_PATH.*not a URL/);
    expect(() => normalizeBasePath('//cdn.example.com/app/')).toThrow(/not a URL/);
    expect(() => normalizeBasePath('./app/')).toThrow(/not a relative path/);
    expect(() => normalizeBasePath('../app/')).toThrow(/not a relative path/);
    expect(() => normalizeBasePath('/app/?v=1')).toThrow(/query or a fragment/);
    expect(() => normalizeBasePath('/app/#top')).toThrow(/query or a fragment/);
  });

  it('rejects dot segments and whitespace inside the path', () => {
    expect(() => normalizeBasePath('/app/..')).toThrow(/"\." or "\.\." segments/);
    expect(() => normalizeBasePath('/./app/')).toThrow(/segments/);
    expect(() => normalizeBasePath('/app/../other/')).toThrow(/segments/);
    expect(() => normalizeBasePath('/ap p/')).toThrow(/whitespace/);
    expect(() => normalizeBasePath('/app\t/')).toThrow(/whitespace/);
    expect(() => normalizeBasePath('/app\u0000/')).toThrow(/whitespace/);
  });
});
