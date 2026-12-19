import { forwardRef, type HTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export const badgeVariants = {
  neutral: 'border-(--color-line) bg-(--color-surface-muted) text-(--color-ink-muted)',
  brand: 'border-transparent bg-(--color-brand-soft) text-(--color-brand-strong)',
  success: 'border-transparent bg-(--color-success-soft) text-(--color-success)',
  warning: 'border-transparent bg-(--color-brand-soft) text-(--color-brand-strong)',
  danger: 'border-transparent bg-(--color-danger-soft) text-(--color-danger)'
} as const;

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement> {
  tone?: keyof typeof badgeVariants;
}

export const Badge = forwardRef<HTMLSpanElement, BadgeProps>(function Badge(
  { className, tone = 'neutral', ...props },
  ref
) {
  return (
    <span
      ref={ref}
      className={cn(
        'inline-flex items-center gap-1 rounded-full border px-2.5 py-0.5 text-xs font-semibold',
        badgeVariants[tone],
        className
      )}
      {...props}
    />
  );
});
