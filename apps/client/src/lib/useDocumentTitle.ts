import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';

/** Keeps the document title in sync with the active route and locale. */
export function useDocumentTitle(key: string, options?: Record<string, unknown>): void {
  // useTranslation re-renders on language changes, so the derived title (and the effect) follow.
  const { t } = useTranslation();
  const title = t(key, options ?? {});

  useEffect(() => {
	document.title = title;
  }, [title]);
}
