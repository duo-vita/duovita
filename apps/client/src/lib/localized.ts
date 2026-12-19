import type { CatalogItem, LocalizedName, ParticipantView } from '@duovita/api-client';

/** Picks the localized value for the active UI locale, falling back to English. */
export function pickLocalized(name: LocalizedName, locale: string): string {
  return name[locale === 'ru' ? 'ru' : 'en'] ?? name.en;
}

export function localizedName(item: CatalogItem, locale: string): string {
  return pickLocalized(item.name, locale);
}

export function participantName(participant: ParticipantView, locale: string): string {
  return pickLocalized(participant.displayName, locale);
}
