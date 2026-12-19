import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';

export function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <div className="mx-auto max-w-xl">
      <Alert tone="info">
        <AlertTitle>{t('app.notFoundTitle')}</AlertTitle>
        <AlertDescription>{t('app.notFoundBody')}</AlertDescription>
        <div className="mt-3">
          <Button asChild variant="secondary">
            <Link to="/">{t('app.backHome')}</Link>
          </Button>
        </div>
      </Alert>
    </div>
  );
}
