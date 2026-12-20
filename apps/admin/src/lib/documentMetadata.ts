import i18n from '../i18n';

/** Applies localized document title, description and lang, and keeps them in sync. */
export function applyDocumentMetadata(): void {
  if (typeof document === 'undefined') return;
  document.title = i18n.t('app.metaTitle');
  document.documentElement.lang = i18n.language;
  document
    .querySelector('meta[name="description"]')
    ?.setAttribute('content', i18n.t('app.metaDescription'));
}

export function bindDocumentMetadata(): void {
  applyDocumentMetadata();
  i18n.on('languageChanged', applyDocumentMetadata);
}
