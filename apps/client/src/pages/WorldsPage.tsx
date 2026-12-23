import { useTranslation } from 'react-i18next';
import { useWorlds } from '../api/queries';
import { useProgressionSignals } from '../hooks/useProgressionSignals';
import { WorldCard } from '../components/world/WorldCard';
import { ProgressionPanel } from '../components/progression/ProgressionPanel';
import { RemindersPanel } from '../components/progression/RemindersPanel';
import { EmptyState } from '../components/feedback/EmptyState';
import { ErrorState } from '../components/feedback/ErrorState';
import { LoadingBlock } from '../components/feedback/LoadingBlock';
import { PageHeader } from '../components/layout/PageHeader';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function WorldsPage() {
  const { t } = useTranslation();
  const worlds = useWorlds();
  // Feature #53: live progressionChanged / progressionReminderDelivered invalidations.
  useProgressionSignals();
  useDocumentTitle('worlds.metaTitle');

  if (worlds.isPending) {
    return <LoadingBlock labelKey="app.loading" />;
  }

  if (worlds.isError) {
    return (
      <>
        <PageHeader title={t('worlds.title')} />
        <ErrorState error={worlds.error} titleKey="worlds.loadError" onRetry={() => void worlds.refetch()} />
      </>
    );
  }

  if (worlds.data.length === 0) {
    return (
      <>
        <PageHeader title={t('worlds.title')} subtitle={t('worlds.subtitle')} />
        <EmptyState titleKey="worlds.emptyTitle" bodyKey="worlds.emptyBody" />
      </>
    );
  }

  return (
    <>
      <PageHeader title={t('worlds.title')} subtitle={t('worlds.subtitle')} />
      <div className="grid gap-4 sm:grid-cols-2">
        {worlds.data.map((world) => (
          <WorldCard key={world.worldId} world={world} />
        ))}
      </div>
      <ProgressionPanel />
      <RemindersPanel />
    </>
  );
}
