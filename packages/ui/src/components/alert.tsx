import { forwardRef, type HTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export interface AlertProps extends HTMLAttributes<HTMLDivElement> {
  tone?: 'info' | 'danger' | 'success';
}

const tones = {
  info: 'border-(--color-accent) bg-(--color-accent-soft) text-(--color-ink)',
  danger: 'border-(--color-danger) bg-(--color-danger-soft) text-(--color-ink)',
  success: 'border-(--color-success) bg-(--color-success-soft) text-(--color-ink)'
} as const;

export const Alert = forwardRef<HTMLDivElement, AlertProps>(function Alert(
  { className, tone = 'info', role = 'alert', ...props },
  ref
) {
  return (
    <div
      ref={ref}
      role={role}
      className={cn('rounded-(--radius-md) border p-4 text-sm', tones[tone], className)}
      {...props}
    />
  );
});

export function AlertTitle({ className, ...props }: HTMLAttributes<HTMLHeadingElement>) {
  return <h3 className={cn('font-semibold', className)} {...props} />;
}

export function AlertDescription({ className, ...props }: HTMLAttributes<HTMLParagraphElement>) {
  return <p className={cn('mt-1 text-(--color-ink-muted)', className)} {...props} />;
}
