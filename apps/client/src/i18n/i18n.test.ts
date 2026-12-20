import { describe, expect, it } from 'vitest';
import i18n from './index';
import { initI18n, resources } from './index';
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

describe('i18n resources', () => {
  const flatRu = flatten(ru as Dictionary);
  const flatEn = flatten(en as Dictionary);

  it('has identical key sets in ru and en', () => {
	expect(Object.keys(flatRu).sort()).toEqual(Object.keys(flatEn).sort());
  });

  it('never ships empty translations', () => {
	for (const value of Object.values(flatRu)) expect(value.trim().length).toBeGreaterThan(0);
	for (const value of Object.values(flatEn)) expect(value.trim().length).toBeGreaterThan(0);
  });

  it('resolves every ru key through i18next without returning the key itself', async () => {
	await initI18n('ru');
	for (const key of Object.keys(flatRu)) {
	  const value = i18n.t(key);
	  expect(typeof value).toBe('string');
	  expect(value).not.toBe(key);
	}
  });

  it('formats ICU plurals with Russian rules', async () => {
	await initI18n('ru');
	expect(i18n.t('purchases.count', { count: 1 })).toBe('1 покупка');
	expect(i18n.t('purchases.count', { count: 3 })).toBe('3 покупки');
	expect(i18n.t('purchases.count', { count: 5 })).toBe('5 покупок');
	expect(i18n.t('purchases.count', { count: 21 })).toBe('21 покупка');
  });

  it('formats ICU plurals with English rules', async () => {
	await initI18n('en');
	expect(i18n.t('purchases.count', { count: 1 })).toBe('1 purchase');
	expect(i18n.t('purchases.count', { count: 2 })).toBe('2 purchases');
	expect(i18n.t('world.inventoryCount', { count: 4 })).toBe('4 items');
  });

  it('interpolates named values', async () => {
	await initI18n('ru');
	expect(i18n.t('auth.signedInAs', { name: 'Алиса' })).toBe('Вы вошли как Алиса');
	expect(i18n.t('worlds.worldLabel', { worldId: 'demo-world-1' })).toBe('Мир demo-world-1');
  });

  it('exposes both supported locales with a Russian fallback', () => {
	expect(Object.keys(resources).sort()).toEqual(['en', 'ru']);
	expect(i18n.options.fallbackLng).toEqual(['ru']);
  });
});
