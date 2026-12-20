export function PageHeader({ title, subtitle }: { title: string; subtitle?: string }) {
  return (
    <div className="mb-6">
      <h1 className="text-2xl font-bold tracking-tight text-(--color-ink)">{title}</h1>
      {subtitle ? <p className="mt-1 max-w-2xl text-sm text-(--color-ink-muted)">{subtitle}</p> : null}
    </div>
  );
}
