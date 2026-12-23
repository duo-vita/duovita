/** Locale-aware formatting helpers shared by the admin console. */
export function formatDv(amount: number, locale: string): string {
  return `${formatNumber(amount, locale)} DV`;
}

export function formatNumber(value: number, locale: string): string {
  return new Intl.NumberFormat(locale, { maximumFractionDigits: 0 }).format(value);
}

/** Formats an authoritative UTC timestamp for the current locale; empty for invalid input. */
export function formatDateTime(createdAtUtc: string | null | undefined, locale: string): string {
  if (!createdAtUtc) return '';
  const date = new Date(createdAtUtc);
  if (Number.isNaN(date.getTime())) return '';
  return new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short' }).format(date);
}
