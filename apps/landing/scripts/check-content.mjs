import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import en from '../src/i18n/en.mjs';
import ru from '../src/i18n/ru.mjs';

/**
 * Landing content gate (run by `pnpm --filter @duovita/landing test`).
 * Enforces the product/vision constraints that are easier to check than to review by eye:
 * RU/EN key parity, adults-only copy, no forbidden CTAs, no consent checkbox,
 * no validity claims and no API dependency.
 */

const failures = [];

function flatten(value, prefix = '') {
  const result = {};
  for (const [key, child] of Object.entries(value)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (child && typeof child === 'object') Object.assign(result, flatten(child, path));
    else result[path] = child;
  }
  return result;
}

const flatRu = flatten(ru);
const flatEn = flatten(en);

const ruKeys = Object.keys(flatRu).sort();
const enKeys = Object.keys(flatEn).sort();
if (JSON.stringify(ruKeys) !== JSON.stringify(enKeys)) {
  const onlyRu = ruKeys.filter((key) => !enKeys.includes(key));
  const onlyEn = enKeys.filter((key) => !ruKeys.includes(key));
  failures.push(`locale key mismatch: only ru [${onlyRu}] only en [${onlyEn}]`);
}

for (const [key, value] of Object.entries({ ...flatRu, ...flatEn })) {
  if (typeof value === 'string' && value.trim() === '') failures.push(`empty translation for ${key}`);
}

const forbidden = [
  'попробовать игровой сценарий',
  'поделиться мнением',
  'гипотез',
  'hypothes',
  'валидност',
  'validity',
  'validated',
  'доказан',
  'proven'
];

const overclaims = [
  'Это указано на каждом экране и в правилах.',
  'Блокировка, жалоба и выход доступны сразу.',
  'Жалобы разбирают люди, решение можно обжаловать.',
  'This is stated on every screen and in the rules.',
  'Blocking, reporting and leaving are available immediately.',
  'Reports are reviewed by people and decisions can be appealed.'
];

for (const [locale, dictionary] of [
  ['ru', flatRu],
  ['en', flatEn]
]) {
  for (const phrase of [...forbidden, ...overclaims]) {
    for (const [key, value] of Object.entries(dictionary)) {
      if (typeof value === 'string' && value.toLowerCase().includes(phrase)) {
        failures.push(`${locale}.${key} contains forbidden phrase "${phrase}"`);
      }
    }
  }
}

const adultsOnlyRu = Object.values(flatRu).some((value) => typeof value === 'string' && value.includes('Только для совершеннолетних'));
const adultsOnlyEn = Object.values(flatEn).some((value) => typeof value === 'string' && value.toLowerCase().includes('adults only'));
if (!adultsOnlyRu) failures.push('ru copy must state "Только для совершеннолетних"');
if (!adultsOnlyEn) failures.push('en copy must state "Adults only"');

// Safety copy must not overclaim unimplemented 001 features: every item needs an explicit
// demo/release/planned marker so readers can tell what exists now and what is planned.
const transparencyRu = [/демо 001/i, /релизе/i, /планируется/i];
const transparencyEn = [/demo 001/i, /release/i, /planned/i];
ru.safety.items.forEach((item, index) => {
  if (!transparencyRu.some((pattern) => pattern.test(item.body))) {
    failures.push(`ru safety item ${index + 1} ("${item.title}") must state its demo/release status`);
  }
});
en.safety.items.forEach((item, index) => {
  if (!transparencyEn.some((pattern) => pattern.test(item.body))) {
    failures.push(`en safety item ${index + 1} ("${item.title}") must state its demo/release status`);
  }
});

const root = join(process.cwd(), 'src');
const astroFiles = [];
(function walk(dir) {
  for (const entry of readdirSync(dir)) {
    const fullPath = join(dir, entry);
    if (statSync(fullPath).isDirectory()) walk(fullPath);
    else if (fullPath.endsWith('.astro')) astroFiles.push(fullPath);
  }
})(root);

for (const file of astroFiles) {
  const source = readFileSync(file, 'utf8');
  if (/type\s*=\s*["']checkbox["']/i.test(source)) {
    failures.push(`${file} contains a consent checkbox (forbidden on the landing)`);
  }
  if (/\bfetch\s*\(/.test(source) || source.includes('/api/')) {
    failures.push(`${file} references an API; the landing must stay static and API-free`);
  }
}

// Both locales ship a real 404 page (Caddy serves /404.html through handle_errors).
for (const page of ['404.astro', join('en', '404.astro')]) {
  const source = astroFiles.find((file) => file.endsWith(join('pages', page)));
  if (!source) failures.push(`missing localized 404 page src/pages/${page}`);
  else if (!readFileSync(source, 'utf8').includes('{t.notFound.title}')) {
    failures.push(`src/pages/${page} must render the localized notFound.title`);
  }
}

// The header navigation needs its own accessible name, not the language-switch label.
const header = astroFiles.find((file) => file.endsWith(join('components', 'Header.astro')));
if (!header) failures.push('missing Header.astro');
else if (!readFileSync(header, 'utf8').includes('<nav aria-label={t.nav.main}')) {
  failures.push('Header.astro must label the <nav> with t.nav.main');
}

const fakeCounts = /\b\d{2,}\s*(пользовател|участник|users|members)\b/i;
for (const [locale, dictionary] of [
  ['ru', flatRu],
  ['en', flatEn]
]) {
  for (const [key, value] of Object.entries(dictionary)) {
    if (typeof value === 'string' && fakeCounts.test(value)) {
      failures.push(`${locale}.${key} looks like a fabricated user count`);
    }
  }
}

if (failures.length > 0) {
  console.error('Landing content check failed:');
  for (const failure of failures) console.error(` - ${failure}`);
  process.exit(1);
}

console.log(`Landing content check passed: ${ruKeys.length} keys, ${astroFiles.length} Astro files.`);
