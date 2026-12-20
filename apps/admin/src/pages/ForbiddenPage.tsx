import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { Alert, AlertDescription, Button } from '@duovita/ui';
import { PageHeader } from '../components/PageHeader';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function ForbiddenPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  useDocumentTitle('forbidden.title');
  return (
	<div className="mx-auto max-w-xl">
	  <PageHeader title={t('forbidden.title')} />
	  <Alert tone="danger" aria-label={t('forbidden.title')}>
		<AlertDescription className="mt-0">{t('forbidden.body')}</AlertDescription>
		<div className="mt-3">
		  <Button variant="secondary" onClick={() => void navigate('/login')}>
			{t('forbidden.back')}
		  </Button>
		</div>
	  </Alert>
	</div>
  );
}
