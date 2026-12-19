import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { errorDetail, errorMessageKey } from '../../lib/problem';

interface ErrorStateProps {
  error: unknown;
  titleKey?: string;
  onRetry?: () => void;
}

export function ErrorState({ error, titleKey, onRetry }: ErrorStateProps) {
  const { t } = useTranslation();
  const detail = errorDetail(error);
  const title = titleKey ?? errorMessageKey(error);

  return (
    <Alert tone="danger">
      <AlertTitle>{t(title)}</AlertTitle>
      {detail ? <AlertDescription>{t('errors.details', { detail })}</AlertDescription> : null}
      {onRetry ? (
        <div className="mt-3">
          <Button variant="secondary" onClick={onRetry}>
            {t('errors.retry')}
          </Button>
        </div>
      ) : null}
    </Alert>
  );
}
