import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle } from '@duovita/ui';

interface EmptyStateProps {
  titleKey: string;
  bodyKey: string;
  action?: ReactNode;
}

export function EmptyState({ titleKey, bodyKey, action }: EmptyStateProps) {
  const { t } = useTranslation();
  return (
    <Alert tone="info" role="status">
      <AlertTitle>{t(titleKey)}</AlertTitle>
      <AlertDescription>{t(bodyKey)}</AlertDescription>
      {action ? <div className="mt-3">{action}</div> : null}
    </Alert>
  );
}
