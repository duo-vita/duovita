/** Locale-aware formatting helpers shared by the admin console. */
export function formatDv(amount: number, locale: string): string {
  return `${formatNumber(amount, locale)} DV`;
}

export function formatNumber(value: number, locale: string): string {
  return new Intl.NumberFormat(locale, { maximumFractionDigits: 0 }).format(value);
}
