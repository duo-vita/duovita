import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import i18n, { initI18n } from './index';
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

const ROOT = join(process.cwd(), 'src');

function sourceFiles(dir: string, accumulator: string[] = []): string[] {
  for (const entry of readdirSync(dir)) {
	const fullPath = join(dir, entry);
	if (statSync(fullPath).isDirectory()) {
	  if (entry === 'test' || entry === 'locales') continue;
	  sourceFiles(fullPath, accumulator);
	} else if (/\.(ts|tsx)$/.test(entry) && !/\.test\.(ts|tsx)$/.test(entry)) {
	  accumulator.push(fullPath);
	}
  }
  return accumulator;
}

/** Collects literal `t('key')` usages, skipping dynamic template keys. */
function literalKeys(files: string[]): Set<string> {
  const keys = new Set<string>();
  const pattern = /[^A-Za-z0-9_$]t\(\s*(['"])([^'"]+)\1/g;
  for (const file of files) {
	const content = readFileSync(file, 'utf8');
	for (const match of content.matchAll(pattern)) {
	  keys.add(match[2] ?? '');
	}
  }
  return keys;
}

describe('i18n key usage', () => {
  const flatRu = flatten(ru as Dictionary);
  const flatEn = flatten(en as Dictionary);
  const files = sourceFiles(ROOT);
  const usedKeys = literalKeys(files);

  it('finds literal translation calls in the source tree', () => {
	expect(files.length).toBeGreaterThan(5);
	expect(usedKeys.size).toBeGreaterThan(20);
  });

  it('every literal key exists in both locales', () => {
	const missing = [...usedKeys].filter((key) => !(key in flatRu) || !(key in flatEn));
	expect(missing).toEqual([]);
  });

  it('covers dynamic status keys in both locales', () => {
	for (const status of ['proposed', 'confirmed', 'cancelled', 'expired']) {
	  expect(flatRu[`purchases.status.${status}`]).toBeTruthy();
	  expect(flatEn[`purchases.status.${status}`]).toBeTruthy();
	}
	for (const participant of ['alice', 'bob', 'mallory']) {
	  expect(flatRu[`auth.participants.${participant}`]).toBeTruthy();
	  expect(flatEn[`auth.participants.${participant}`]).toBeTruthy();
	}
	for (const task of ['plant', 'dishes', 'sofa']) {
	  expect(flatRu[`world.tasks.${task}`]).toBeTruthy();
	  expect(flatEn[`world.tasks.${task}`]).toBeTruthy();
	}
  });

  it('switching locale changes the resolved text', async () => {
	await initI18n('ru');
	expect(i18n.t('app.tagline')).toContain('мини-жизнь');
	await i18n.changeLanguage('en');
	expect(i18n.t('app.tagline')).toContain('miniature life');
	await initI18n('ru');
  });
});
