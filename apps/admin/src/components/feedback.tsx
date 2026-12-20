import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button } from '@duovita/ui';
import { errorDetail, errorTraceId, errorMessageKey } from '../lib/problem';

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

/**
 * Localized error state: end users get a localized generic explanation, while the raw
 * server `problem.detail`/message is kept in a collapsed technical section so the UI never
 * mixes an untranslated server string into a localized page.
 */
export function ErrorState({ error, titleKey, onRetry }: ErrorStateProps) {
  const { t } = useTranslation();
  const detail = errorDetail(error);
  const traceId = errorTraceId(error);
  return (
	<Alert tone="danger">
	  <AlertTitle>{t(titleKey ?? errorMessageKey(error))}</AlertTitle>
	  <AlertDescription>{t('errors.genericDetail')}</AlertDescription>
	  {detail ? (
		<details className="mt-2 text-xs">
		  <summary className="cursor-pointer rounded-(--radius-sm) text-(--color-ink-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)">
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
			{t('app.retry')}
		  </Button>
		</div>
	  ) : null}
	</Alert>
  );
}
