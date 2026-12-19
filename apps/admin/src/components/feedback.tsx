import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { errorDetail, errorMessageKey } from '../lib/problem';

export function LoadingBlock() {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-40 items-center justify-center" role="status" aria-live="polite">
      <span className="inline-flex items-center gap-2 text-sm text-(--color-ink-muted)">
        <span
          aria-hidden="true"
          className="size-4 animate-spin rounded-full border-2 border-(--color-line) border-t-(--color-brand)"
        />
        {t('app.loading')}
      </span>
    </div>
  );
}

interface ErrorStateProps {
  error: unknown;
  titleKey?: string;
  onRetry?: () => void;
}

export function ErrorState({ error, titleKey, onRetry }: ErrorStateProps) {
  const { t } = useTranslation();
  const detail = errorDetail(error);
  return (
    <Alert tone="danger">
      <AlertTitle>{t(titleKey ?? errorMessageKey(error))}</AlertTitle>
      {detail ? <AlertDescription>{t('errors.details', { detail })}</AlertDescription> : null}
      {onRetry ? (
        <div className="mt-3">
          <Button variant="secondary" onClick={onRetry}>
            {t('app.retry')}
          </Button>
        </div>
      ) : null}
    </Alert>
  );
}
