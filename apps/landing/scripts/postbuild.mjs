import { copyFileSync, existsSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Post-build steps for the static landing (no API, no runtime behaviour):
 * 1. Astro's directory format emits the English 404 as `en/404/index.html`; also emit
 *    `en/404.html` so the web server can serve a localized English 404 from `handle_errors`.
 * 2. Fail the build if either localized 404 page is missing.
 */
const dist = join(process.cwd(), 'dist');
const russian404 = join(dist, '404.html');
const english404Directory = join(dist, 'en', '404', 'index.html');
const english404File = join(dist, 'en', '404.html');

for (const file of [russian404, english404Directory]) {
  if (!existsSync(file)) {
    console.error(`Landing build is missing the localized 404 page ${file}`);
    process.exit(1);
  }
}

mkdirSync(join(dist, 'en'), { recursive: true });
copyFileSync(english404Directory, english404File);
console.log(`Landing postbuild: 404.html and en/404.html are available for handle_errors.`);
