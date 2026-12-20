import { describe, expect, it } from 'vitest';
import { applyDocumentMetadata } from '../lib/documentMetadata';
import { initI18n } from './index';
import i18n from './index';
import en from './locales/en.json';
import ru from './locales/ru.json';

type Dictionary = { [key: string]: string | Dictionary };

function flatten(dictionary: Dictionary, prefix = ''): Record<string, string> {
  const result: Record<string, string> = {};
  for (const [key, value] of Object.entries(dictionary)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (typeof value === 'string') result[path] = value;
    else Object.assign(result, flatten(value, path));
  }
  return result;
}

describe('admin i18n', () => {
  const flatRu = flatten(ru as Dictionary);
  const flatEn = flatten(en as Dictionary);

  it('has identical key sets', () => {
    expect(Object.keys(flatRu).sort()).toEqual(Object.keys(flatEn).sort());
  });

  it('resolves every key in both locales', async () => {
    await initI18n('ru');
    for (const key of Object.keys(flatRu)) {
      expect(i18n.t(key)).not.toBe(key);
    }
    await initI18n('en');
    for (const key of Object.keys(flatEn)) {
      expect(i18n.t(key)).not.toBe(key);
    }
  });

  it('formats ICU plurals', async () => {
    await initI18n('ru');
    expect(i18n.t('worlds.count', { count: 1 })).toBe('1 покупка');
    expect(i18n.t('worlds.count', { count: 4 })).toBe('4 покупки');
    expect(i18n.t('worlds.count', { count: 7 })).toBe('7 покупок');
    await initI18n('en');
    expect(i18n.t('worlds.count', { count: 2 })).toBe('2 purchases');
  });

  it('ships the 403 copy in both locales', async () => {
    await initI18n('ru');
    expect(i18n.t('forbidden.title')).toContain('403');
    expect(i18n.t('errors.forbidden')).toContain('администратора');
    await initI18n('en');
    expect(i18n.t('forbidden.title')).toContain('403');
    expect(i18n.t('errors.forbidden')).toContain('administrator');
  });

  it('provides localized document metadata and applies it to the document', async () => {
    document.head.insertAdjacentHTML('beforeend', '<meta name="description" content="static placeholder">');
    await initI18n('ru');
    expect(i18n.t('app.metaTitle')).toContain('DuoVita Admin');
    expect(i18n.t('app.metaDescription')).not.toBe('app.metaDescription');
    expect(i18n.t('auth.metaTitle')).toContain('DuoVita Admin');

    applyDocumentMetadata();
    expect(document.title).toBe(i18n.t('app.metaTitle'));
    expect(document.documentElement.lang).toBe('ru');
    expect(document.querySelector('meta[name="description"]')?.getAttribute('content')).toBe(i18n.t('app.metaDescription'));

    await initI18n('en');
    expect(i18n.t('app.metaTitle')).not.toBe(i18n.t('app.metaTitle', { lng: 'ru' }));
    expect(i18n.t('app.metaDescription')).not.toBe('app.metaDescription');
    applyDocumentMetadata();
    expect(document.documentElement.lang).toBe('en');
    expect(document.title).toBe(i18n.t('app.metaTitle'));
  });

  it('does not ship replaced or unused keys', () => {
    for (const flat of [flatRu, flatEn]) {
      expect(flat).not.toHaveProperty('errors.details');
      expect(flat).not.toHaveProperty('worlds.version');
    }
  });
});
