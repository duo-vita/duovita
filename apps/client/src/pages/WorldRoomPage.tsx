import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router-dom';
import type { CatalogItem } from '@duovita/api-client';
import { Alert, AlertDescription, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { useConfirmPurchase, useProposePurchase } from '../api/mutations';
import { useCatalog, usePurchases, useSession, useWorld } from '../api/queries';
import { ApartmentGame } from '../components/world/ApartmentGame';
import { BudgetMeter } from '../components/world/BudgetMeter';
import { CatalogGrid } from '../components/world/CatalogGrid';
import { InventoryList } from '../components/world/InventoryList';
import { ParticipantsList } from '../components/world/ParticipantsList';
import { PurchaseList } from '../components/world/PurchaseList';
import { PurchaseProposalDialog, type ProposalSubmitValue } from '../components/world/PurchaseProposalDialog';
import { ErrorState } from '../components/feedback/ErrorState';
import { LiveStatus } from '../components/feedback/LiveStatus';
import { LoadingBlock } from '../components/feedback/LoadingBlock';
import { PageHeader } from '../components/layout/PageHeader';
import { useWorldLiveUpdates } from '../hooks/useWorldLiveUpdates';
import { errorMessageKey, isApiError } from '../lib/problem';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function WorldRoomPage() {
  const { worldId = '' } = useParams();
  const { t } = useTranslation();
  const navigate = useNavigate();
  useDocumentTitle('world.metaTitle', { worldId });

  const session = useSession();
  const world = useWorld(worldId);
  const purchases = usePurchases(worldId);
  const catalog = useCatalog();
  const liveStatus = useWorldLiveUpdates(worldId);
  const propose = useProposePurchase(worldId);
  const confirm = useConfirmPurchase(worldId);

  const [dialogOpen, setDialogOpen] = useState(false);
  const [selectedItem, setSelectedItem] = useState<CatalogItem | null>(null);
  const [announcement, setAnnouncement] = useState<string | null>(null);

  if (world.isPending) {
    return <LoadingBlock labelKey="app.loading" />;
  }

  if (world.isError) {
    if (isApiError(world.error) && world.error.status === 403) {
      return (
        <div className="mx-auto max-w-xl">
          <PageHeader title={t('world.accessDeniedTitle')} />
          <Alert tone="danger" aria-label={t('world.accessDeniedTitle')}>
            <AlertDescription className="mt-0">{t('world.accessDeniedBody')}</AlertDescription>
            <div className="mt-3">
              <Button variant="secondary" onClick={() => void navigate('/')}>
                {t('app.backHome')}
              </Button>
            </div>
          </Alert>
        </div>
      );
    }
    return (
      <>
        <PageHeader title={t('worlds.worldLabel', { worldId })} />
        <ErrorState error={world.error} onRetry={() => void world.refetch()} />
      </>
    );
  }

  const currentUser = session.data?.userName ?? '';
  const catalogItems = catalog.data?.items ?? [];

  function openProposal(item: CatalogItem): void {
    setSelectedItem(item);
    setDialogOpen(true);
  }

  function submitProposal(value: ProposalSubmitValue): void {
    if (!selectedItem) return;
    propose.mutate(
      { itemId: selectedItem.itemId, quantity: value.quantity, note: value.note },
      {
        onSuccess: () => {
          setDialogOpen(false);
          setSelectedItem(null);
          setAnnouncement(t('catalog.created'));
        }
      }
    );
  }

  function confirmPurchase(purchaseId: string): void {
    confirm.mutate(purchaseId, {
      onSuccess: () => setAnnouncement(t('purchases.confirmed'))
    });
  }

  function refreshAll(): void {
    void world.refetch();
    void purchases.refetch();
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('worlds.worldLabel', { worldId })}
        subtitle={t('purchases.subtitle')}
        actions={
          <>
            <LiveStatus status={liveStatus} />
            <Button variant="secondary" size="sm" onClick={refreshAll}>
              {t('world.refresh')}
            </Button>
          </>
        }
      />

      <p role="status" aria-live="polite" className="sr-only">
        {announcement}
      </p>

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-1">
          <CardTitle className="text-base">{t('world.budget')}</CardTitle>
          <div className="mt-3">
            <BudgetMeter budget={world.data.budget} />
          </div>
        </Card>
        <Card className="lg:col-span-2">
          <CardTitle className="text-base">{t('world.inventoryTitle')}</CardTitle>
          <div className="mt-3">
            <InventoryList inventory={world.data.inventory} catalog={catalogItems} />
          </div>
          <div className="mt-4 border-t border-(--color-line) pt-4">
            <h3 className="text-sm font-semibold text-(--color-ink)">{t('world.participantsTitle')}</h3>
            <div className="mt-2">
              <ParticipantsList world={world.data} currentUser={currentUser} />
            </div>
          </div>
        </Card>
      </div>

      <Card>
        <CardTitle className="text-base">{t('catalog.title')}</CardTitle>
        <CardDescription>{t('catalog.subtitle')}</CardDescription>
        <div className="mt-4">
          {catalog.isPending ? (
            <LoadingBlock labelKey="app.loading" />
          ) : catalog.isError ? (
            <ErrorState error={catalog.error} titleKey="catalog.loadError" onRetry={() => void catalog.refetch()} />
          ) : (
            <CatalogGrid items={catalogItems} onPropose={openProposal} disabled={propose.isPending} />
          )}
        </div>
      </Card>

      <Card>
        <CardTitle className="text-base">{t('purchases.title')}</CardTitle>
        <CardDescription>{t('purchases.subtitle')}</CardDescription>
        {confirm.isError ? (
          <div className="mt-3">
            <ErrorState error={confirm.error} titleKey="purchases.confirmFailed" />
          </div>
        ) : null}
        <div className="mt-4">
          {purchases.isPending ? (
            <LoadingBlock labelKey="app.loading" />
          ) : purchases.isError ? (
            <ErrorState error={purchases.error} titleKey="purchases.loadError" onRetry={() => void purchases.refetch()} />
          ) : (
            <PurchaseList
              purchases={purchases.data}
              catalog={catalogItems}
              participants={world.data.participants}
              currentUser={currentUser}
              onConfirm={confirmPurchase}
              confirmingId={confirm.isPending ? (confirm.variables ?? null) : null}
            />
          )}
        </div>
      </Card>

      <ApartmentGame />

      <PurchaseProposalDialog
        item={selectedItem}
        open={dialogOpen}
        onOpenChange={setDialogOpen}
        onSubmit={submitProposal}
        pending={propose.isPending}
        error={propose.isError ? t(errorMessageKey(propose.error)) : null}
      />
    </div>
  );
}
