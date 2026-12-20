import { describe, expect, it } from 'vitest';
import { cn } from './cn';

describe('cn', () => {
  it('merges conditional classes and removes conflicting Tailwind utilities', () => {
    const isHidden = false;
    expect(cn('px-2', isHidden && 'hidden', 'px-4')).toBe('px-4');
  });

  it('keeps unrelated utilities', () => {
    expect(cn('rounded-lg', 'bg-surface', { 'text-ink': true })).toBe('rounded-lg bg-surface text-ink');
  });
});
