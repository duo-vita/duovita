import { forwardRef, type InputHTMLAttributes, type LabelHTMLAttributes } from 'react';
import * as LabelPrimitive from '@radix-ui/react-label';
import { cn } from '../lib/cn';

export const Input = forwardRef<HTMLInputElement, InputHTMLAttributes<HTMLInputElement>>(function Input(
  { className, ...props },
  ref
) {
  return (
    <input
      ref={ref}
      className={cn(
        'h-11 w-full rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm text-(--color-ink) placeholder:text-(--color-ink-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 focus-visible:ring-offset-(--color-canvas) disabled:opacity-60',
        className
      )}
      {...props}
    />
  );
});

export const Label = forwardRef<HTMLLabelElement, LabelHTMLAttributes<HTMLLabelElement> & { htmlFor?: string }>(
  function Label({ className, ...props }, ref) {
    return (
      <LabelPrimitive.Root
        ref={ref}
        className={cn(
          'mb-1.5 block text-sm font-medium text-(--color-ink)',
          'data-[disabled]:cursor-not-allowed data-[disabled]:opacity-60',
          className
        )}
        {...props}
      />
    );
  }
);
