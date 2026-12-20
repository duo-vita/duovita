import { useRouteError } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { useDocumentTitle } from '../lib/useDocumentTitle';

/** Router error boundary: keeps a rendering/routing failure from showing a developer stack. */
export function RouteErrorPage() {
  const { t } = useTranslation();
  useDocumentTitle('errors.routeErrorTitle');
  const error = useRouteError();
  void error;
  return (
    <div className="mx-auto max-w-xl">
      <h1 className="mb-4 text-2xl font-bold tracking-tight text-(--color-ink)">
        {t('errors.routeErrorTitle')}
      </h1>
      <Alert tone="danger">
        <AlertTitle className="sr-only">{t('errors.routeErrorTitle')}</AlertTitle>
        <AlertDescription>{t('errors.routeErrorBody')}</AlertDescription>
        <div className="mt-3">
          <Button onClick={() => window.location.reload()}>{t('app.retry')}</Button>
        </div>
      </Alert>
    </div>
  );
}
