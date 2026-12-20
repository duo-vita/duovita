import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { Alert, AlertDescription, Button } from '@duovita/ui';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function NotFoundPage() {
  const { t } = useTranslation();
  useDocumentTitle('app.notFoundTitle');
  return (
	<div className="mx-auto max-w-xl">
	  <h1 className="mb-4 text-2xl font-bold tracking-tight text-(--color-ink)">{t('app.notFoundTitle')}</h1>
	  <Alert tone="info" aria-label={t('app.notFoundTitle')}>
		<AlertDescription className="mt-0">{t('app.notFoundBody')}</AlertDescription>
		<div className="mt-3">
		  <Button asChild variant="secondary">
			<Link to="/">{t('app.backHome')}</Link>
		  </Button>
		</div>
	  </Alert>
	</div>
  );
}
