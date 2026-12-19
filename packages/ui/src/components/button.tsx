import { cva, type VariantProps } from 'class-variance-authority';
import { Slot } from '@radix-ui/react-slot';
import { forwardRef, type ButtonHTMLAttributes } from 'react';
import { cn } from '../lib/cn';

export const buttonVariants = cva(
  'inline-flex items-center justify-center gap-2 rounded-(--radius-md) border border-transparent font-semibold transition-[background-color,border-color,color,box-shadow] duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 focus-visible:ring-offset-(--color-canvas) disabled:cursor-not-allowed disabled:opacity-60',
  {
    variants: {
      variant: {
        primary: 'bg-(--color-brand) text-white hover:bg-(--color-brand-strong) active:bg-(--color-brand-strong)',
        secondary:
          'border-(--color-line) bg-(--color-surface) text-(--color-ink) hover:bg-(--color-surface-muted)',
        ghost: 'text-(--color-ink) hover:bg-(--color-surface-muted)',
        danger: 'bg-(--color-danger) text-white hover:opacity-90',
        'accent-outline':
          'border-(--color-accent) bg-transparent text-(--color-accent) hover:bg-(--color-accent-soft)'
      },
      size: {
        sm: 'h-9 px-3 text-sm',
        md: 'h-11 px-4 text-sm',
        lg: 'h-12 px-6 text-base'
      }
    },
    defaultVariants: {
      variant: 'primary',
      size: 'md'
    }
  }
);

export interface ButtonProps
  extends ButtonHTMLAttributes<HTMLButtonElement>,
    VariantProps<typeof buttonVariants> {
  /** Render the button as the immediate child element (shadcn/Radix pattern). */
  asChild?: boolean;
}

export const Button = forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  { asChild = false, className, variant, size, type = 'button', ...props },
  ref
) {
  const Comp = asChild ? Slot : 'button';
  return <Comp ref={ref} type={type} className={cn(buttonVariants({ variant, size }), className)} {...props} />;
});
