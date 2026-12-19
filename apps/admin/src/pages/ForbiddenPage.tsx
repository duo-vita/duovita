import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';

export function ForbiddenPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  return (
    <Alert tone="danger" role="alert">
      <AlertTitle>{t('forbidden.title')}</AlertTitle>
      <AlertDescription>{t('forbidden.body')}</AlertDescription>
      <div className="mt-3">
        <Button variant="secondary" onClick={() => void navigate('/login')}>
          {t('forbidden.back')}
        </Button>
      </div>
    </Alert>
  );
}
