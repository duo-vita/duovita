import type { CatalogItem } from '@duovita/api-client';

/** Localized catalog name for the admin table, falling back to the raw item id. */
export function localizedName(item: CatalogItem | undefined, locale: string, fallback: string): string {
  if (!item) return fallback;
  return item.name[locale === 'ru' ? 'ru' : 'en'] ?? item.name.en ?? fallback;
}
