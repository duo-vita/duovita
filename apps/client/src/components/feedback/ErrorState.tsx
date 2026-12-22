import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { errorDetail, errorMessageKey, errorTraceId } from '../../lib/problem';

interface ErrorStateProps {
  error: unknown;
  titleKey?: string;
  onRetry?: () => void;
}

/**
 * Localized error state. End users always get a localized title and generic explanation;
 * the raw server `problem.detail`/message is kept in a collapsed technical section so an
 * untranslated server string never appears as the primary copy of a localized screen.
 */
export function ErrorState({ error, titleKey, onRetry }: ErrorStateProps) {
  const { t } = useTranslation();
  const detail = errorDetail(error);
  const traceId = errorTraceId(error);
  const title = titleKey ?? errorMessageKey(error);

  return (
	<Alert tone="danger">
	  <AlertTitle>{t(title)}</AlertTitle>
	  <AlertDescription>{t('errors.genericDetail')}</AlertDescription>
	  {detail ? (
		<details className="mt-2 text-xs">
			<summary className="inline-flex min-h-11 min-w-11 cursor-pointer items-center rounded-(--radius-sm) text-(--color-ink-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)">
			{t('errors.technicalDetails')}
			</summary>
		  <div className="mt-2 grid gap-1 font-mono text-(--color-ink-muted)">
			{traceId ? <p className="break-words">{t('errors.traceId', { traceId })}</p> : null}
			<p className="break-words">{detail}</p>
		  </div>
		</details>
	  ) : null}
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
