import { cn } from '../lib/cn';

export function Spinner({ className, label }: { className?: string; label: string }) {
  return (
    <span role="status" className={cn('inline-flex items-center gap-2 text-sm text-(--color-ink-muted)', className)}>
      <span
        aria-hidden="true"
        className="size-4 animate-spin rounded-full border-2 border-(--color-line) border-t-(--color-brand)"
      />
      <span>{label}</span>
    </span>
  );
}

export function Skeleton({ className, ...props }: React.HTMLAttributes<HTMLDivElement>) {
  return (
    <div
      aria-hidden="true"
      className={cn('animate-pulse rounded-(--radius-md) bg-(--color-surface-muted)', className)}
      {...props}
    />
  );
}
