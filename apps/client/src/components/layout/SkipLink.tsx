import { useTranslation } from 'react-i18next';

export function SkipLink() {
  const { t } = useTranslation();
  return (
    <a
      href="#main"
      className="sr-only focus:not-sr-only focus:absolute focus:left-4 focus:top-4 focus:z-50 focus:rounded-(--radius-md) focus:bg-(--color-brand) focus:px-4 focus:py-2 focus:text-sm focus:font-semibold focus:text-white"
    >
      {t('app.skipToContent')}
    </a>
  );
}
