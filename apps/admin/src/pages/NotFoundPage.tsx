import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function NotFoundPage() {
  const { t } = useTranslation();
  useDocumentTitle('notFound.title');
  return (
    <div className="mx-auto max-w-xl">
      <h1 className="mb-4 text-2xl font-bold tracking-tight text-(--color-ink)">
        {t('notFound.title')}
      </h1>
      <Alert tone="info">
        <AlertTitle className="sr-only">{t('notFound.title')}</AlertTitle>
        <AlertDescription>{t('notFound.body')}</AlertDescription>
        <div className="mt-3">
          <Button variant="secondary" onClick={() => window.location.assign('/')}>
            {t('notFound.home')}
          </Button>
        </div>
      </Alert>
    </div>
  );
}
