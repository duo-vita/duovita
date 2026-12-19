import { useTranslation } from 'react-i18next';
import { isApiError, type AdminWorldView } from '@duovita/api-client';
import { Badge } from '@duovita/ui';
import { useAdminWorlds } from '../api/queries';
import { ErrorState, LoadingBlock } from '../components/feedback';
import { PageHeader } from '../components/PageHeader';
import { formatDv, formatNumber } from '../lib/format';

const STATUS_TONE: Record<string, 'success' | 'brand' | 'neutral' | 'danger'> = {
  confirmed: 'success',
  proposed: 'brand',
  cancelled: 'neutral',
  expired: 'neutral'
};

export function AdminDashboardPage() {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const worlds = useAdminWorlds();

  return (
    <div>
      <PageHeader title={t('worlds.title')} subtitle={t('worlds.subtitle')} />

      {worlds.isPending ? <LoadingBlock /> : null}
      {worlds.isError ? (
        <ErrorState
          error={worlds.error}
          titleKey={isApiError(worlds.error) && worlds.error.status === 403 ? 'errors.forbidden' : 'worlds.loadError'}
          onRetry={() => void worlds.refetch()}
        />
      ) : null}
      {worlds.data && worlds.data.length === 0 ? (
        <p className="text-sm text-(--color-ink-muted)">{t('worlds.emptyBody')}</p>
      ) : null}

      {worlds.data && worlds.data.length > 0 ? (
        <div className="overflow-x-auto rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface)">
          <table className="w-full min-w-[48rem] border-collapse text-left text-sm">
            <caption className="sr-only">{t('worlds.title')}</caption>
            <thead className="bg-(--color-surface-muted) text-xs uppercase tracking-wide text-(--color-ink-muted)">
              <tr>
                <th scope="col" className="px-4 py-3 font-semibold">ID</th>
                <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.version', { version: '' }).replace(':', '').trim()}</th>
                <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.budget')}</th>
                <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.participants')}</th>
                <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.purchases')}</th>
              </tr>
            </thead>
            <tbody>
              {worlds.data.map((world) => (
                <WorldRow key={world.worldId} world={world} />
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </div>
  );

  function WorldRow({ world }: { world: AdminWorldView }) {
    return (
      <tr className="border-t border-(--color-line) align-top">
        <td className="px-4 py-3 font-mono text-xs text-(--color-ink)">{world.worldId}</td>
        <td className="px-4 py-3 tabular-nums text-(--color-ink-muted)">{world.version}</td>
        <td className="px-4 py-3 tabular-nums text-(--color-ink)">{formatDv(world.budget, locale)}</td>
        <td className="px-4 py-3 text-(--color-ink-muted)">{world.participants.join(', ')}</td>
        <td className="px-4 py-3">
          {world.purchases.length === 0 ? (
            <span className="text-xs text-(--color-ink-muted)">{t('worlds.noPurchases')}</span>
          ) : (
            <details>
              <summary className="cursor-pointer text-xs font-semibold text-(--color-accent)">
                {t('worlds.count', { count: world.purchases.length })}
              </summary>
              <ul className="mt-2 space-y-2">
                {world.purchases.map((purchase) => (
                  <li key={purchase.purchaseId} className="rounded-(--radius-md) bg-(--color-surface-muted) p-2 text-xs">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span className="font-medium text-(--color-ink)">
                        {t('worlds.item', { name: purchase.itemId, count: purchase.quantity })}
                      </span>
                      <Badge tone={STATUS_TONE[purchase.status] ?? 'neutral'}>
                        {t(`purchases.status.${purchase.status}`)}
                      </Badge>
                    </div>
                    <p className="mt-1 text-(--color-ink-muted)">
                      {t('worlds.total', { amount: formatNumber(purchase.totalCost, locale) })}
                      {' · '}
                      {t('worlds.proposedBy', { name: purchase.proposedBy })}
                      {purchase.confirmedBy ? ` · ${t('worlds.confirmedBy', { name: purchase.confirmedBy })}` : ''}
                    </p>
                  </li>
                ))}
              </ul>
            </details>
          )}
        </td>
      </tr>
    );
  }
}
