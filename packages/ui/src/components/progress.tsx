import { cn } from '../lib/cn';

export interface ProgressProps {
  /** Current value. */
  value: number;
  /** Maximum value (must be > 0). */
  max: number;
  /** Accessible label for the progress bar. */
  label: string;
  className?: string;
}

export function Progress({ value, max, label, className }: ProgressProps) {
  const safeMax = max > 0 ? max : 1;
  const percent = Math.max(0, Math.min(100, (value / safeMax) * 100));
  return (
    <div
      role="progressbar"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={Math.round(safeMax)}
      aria-valuenow={Math.round(value)}
      className={cn('h-2.5 w-full overflow-hidden rounded-full bg-(--color-surface-muted)', className)}
    >
      <div
        className="h-full rounded-full bg-(--color-brand) transition-[width] duration-300"
        style={{ width: `${percent}%` }}
      />
    </div>
  );
}
