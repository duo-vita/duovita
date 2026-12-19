import { useTranslation } from 'react-i18next';
import { Spinner } from '@duovita/ui';

export function LoadingBlock({ labelKey = 'app.loading' }: { labelKey?: string }) {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-48 items-center justify-center" role="status" aria-live="polite">
      <Spinner label={t(labelKey)} />
    </div>
  );
}
