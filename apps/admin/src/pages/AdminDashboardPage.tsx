import { useTranslation } from 'react-i18next';
import { isApiError, type AdminWorldView, type CatalogItem, type PurchaseView } from '@duovita/api-client';
import { Badge } from '@duovita/ui';
import { useAdminWorlds, useCatalog } from '../api/queries';
import { ErrorState, LoadingBlock } from '../components/feedback';
import { PageHeader } from '../components/PageHeader';
import { formatDv, formatNumber } from '../lib/format';
import { localizedName } from '../lib/localized';
import { useDocumentTitle } from '../lib/useDocumentTitle';

const STATUS_TONE: Record<string, 'success' | 'brand' | 'neutral' | 'danger'> = {
  confirmed: 'success',
  proposed: 'brand',
  cancelled: 'neutral',
  expired: 'neutral'
};

const SCROLL_HINT_ID = 'admin-worlds-scroll-hint';

export function AdminDashboardPage() {
  const { t } = useTranslation();
  useDocumentTitle('worlds.title');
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
		<>
		  <p id={SCROLL_HINT_ID} className="mb-2 text-xs text-(--color-ink-muted)">
			{t('worlds.scrollHint')}
		  </p>
		  <div
			role="region"
			aria-label={t('worlds.scrollRegion')}
			aria-describedby={SCROLL_HINT_ID}
			tabIndex={0}
			className="overflow-x-auto rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2"
		  >
			<WorldsTable worlds={worlds.data} />
		  </div>
		</>
	  ) : null}
	</div>
  );
}

function WorldsTable({ worlds }: { worlds: AdminWorldView[] }) {
  const { t } = useTranslation();
  const catalog = useCatalog();
  const catalogById = new Map((catalog.data?.items ?? []).map((item) => [item.itemId, item]));

  return (
	<table className="w-full min-w-[48rem] border-collapse text-left text-sm">
	  <caption className="sr-only">{t('worlds.tableLabel')}</caption>
	  <thead className="bg-(--color-surface-muted) text-xs uppercase tracking-wide text-(--color-ink-muted)">
		<tr>
		  <th scope="col" className="sticky left-0 z-10 bg-(--color-surface-muted) px-4 py-3 font-semibold">
			{t('worlds.idColumn')}
		  </th>
		  <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.versionColumn')}</th>
		  <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.budget')}</th>
		  <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.participants')}</th>
		  <th scope="col" className="px-4 py-3 font-semibold">{t('worlds.purchases')}</th>
		</tr>
	  </thead>
	  <tbody>
		{worlds.map((world) => (
		  <WorldRow key={world.worldId} world={world} catalogById={catalogById} />
		))}
	  </tbody>
	</table>
  );
}

interface WorldRowProps {
  world: AdminWorldView;
  catalogById: Map<string, CatalogItem>;
}

function WorldRow({ world, catalogById }: WorldRowProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;

  return (
	<tr className="border-t border-(--color-line) align-top">
	  <td className="sticky left-0 z-10 bg-(--color-surface) px-4 py-3 font-mono text-xs text-(--color-ink) whitespace-nowrap">
		{world.worldId}
	  </td>
	  <td className="px-4 py-3 tabular-nums text-(--color-ink-muted)">{world.version}</td>
	  <td className="px-4 py-3 tabular-nums text-(--color-ink)">{formatDv(world.budget, locale)}</td>
	  <td className="px-4 py-3 text-(--color-ink-muted)">{world.participants.join(', ')}</td>
	  <td className="px-4 py-3">
		{world.purchases.length === 0 ? (
		  <span className="text-xs text-(--color-ink-muted)">{t('worlds.noPurchases')}</span>
		) : (
		  <details>
			<summary className="cursor-pointer rounded-(--radius-sm) text-xs font-semibold text-(--color-brand-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)">
			  {t('worlds.count', { count: world.purchases.length })}
			</summary>
			<ul className="mt-2 space-y-2">
			  {world.purchases.map((purchase) => (
				<PurchaseLine key={purchase.purchaseId} purchase={purchase} catalogById={catalogById} />
			  ))}
			</ul>
		  </details>
		)}
	  </td>
	</tr>
  );
}

function PurchaseLine({ purchase, catalogById }: { purchase: PurchaseView; catalogById: Map<string, CatalogItem> }) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const name = localizedName(catalogById.get(purchase.itemId), locale, t('worlds.unknownItem', { itemId: purchase.itemId }));

  return (
	<li className="rounded-(--radius-md) bg-(--color-surface-muted) p-2 text-xs">
	  <div className="flex flex-wrap items-center justify-between gap-2">
		<span className="font-medium text-(--color-ink)">{t('worlds.item', { name, count: purchase.quantity })}</span>
		<Badge tone={STATUS_TONE[purchase.status] ?? 'neutral'}>{t(`purchases.status.${purchase.status}`)}</Badge>
	  </div>
	  <p className="mt-1 text-(--color-ink-muted)">
		{t('worlds.total', { amount: formatNumber(purchase.totalCost, locale) })}
		{' · '}
		{t('worlds.proposedBy', { name: purchase.proposedBy })}
		{purchase.confirmedBy ? ` · ${t('worlds.confirmedBy', { name: purchase.confirmedBy })}` : ''}
	  </p>
	</li>
  );
}
