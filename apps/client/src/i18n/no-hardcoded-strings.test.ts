import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

const ROOT = join(process.cwd(), 'src');
const CYRILLIC = /[\u0400-\u04FF]/;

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

describe('no hardcoded UI strings', () => {
  it('keeps Cyrillic text out of TypeScript sources (only locale JSON contains copy)', () => {
    const offenders: string[] = [];
    for (const file of sourceFiles(ROOT)) {
      const lines = readFileSync(file, 'utf8').split(/\r?\n/);
      lines.forEach((line, index) => {
        if (CYRILLIC.test(line)) offenders.push(`${file}:${index + 1}: ${line.trim()}`);
      });
    }
    expect(offenders).toEqual([]);
  });

  it('does not embed English sentences in components (UI copy comes from i18n)', () => {
    // Guardrail for accidental hardcoded JSX text in user-facing components.
    const files = sourceFiles(ROOT).filter((file) => file.includes(join('components', 'world')));
    const sentence = />[A-Z][a-z]+ [a-z]+/g;
    const offenders: string[] = [];
    for (const file of files) {
      const content = readFileSync(file, 'utf8');
      for (const match of content.matchAll(sentence)) {
        offenders.push(`${file}: ${match[0]}`);
      }
    }
    expect(offenders).toEqual([]);
  });
});
