import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { localizeText, type ChapterCatalogItem, type ChapterLocale } from './types';

interface ChapterCatalogProps {
	readonly locale: ChapterLocale;
	readonly items: readonly ChapterCatalogItem[];
	readonly currency: string;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
	readonly browseOnly?: boolean;
	readonly canFinish: boolean;
	readonly onPropose: (itemId: string) => void;
	readonly onRequestFinish: () => void;
	readonly onReturnToReveal: () => void;
}

export function ChapterCatalog({
	locale,
	items,
	currency,
	isBusy = false,
	isReadOnly = false,
	browseOnly = false,
	canFinish,
	onPropose,
	onRequestFinish,
	onReturnToReveal
}: ChapterCatalogProps) {
	const { t } = useTranslation();
	const purchasable = items.filter((item) => !item.isReserve);

	return (
		<Card>
			<CardTitle>{t(browseOnly ? 'chapter.catalog.browseTitle' : 'chapter.catalog.title')}</CardTitle>
			<CardDescription>{t(browseOnly ? 'chapter.catalog.browseSubtitle' : 'chapter.catalog.subtitle')}</CardDescription>

			{browseOnly ? (
				<Alert tone="info" className="mt-4" role="status">
					<AlertDescription>{t('chapter.catalog.browseBody')}</AlertDescription>
				</Alert>
			) : null}

			{purchasable.length === 0 ? <p className="mt-4 text-sm text-(--color-ink-muted)">{t('chapter.catalog.empty')}</p> : null}
			<ul className="mt-4 grid gap-3 sm:grid-cols-2">
				{purchasable.map((item) => {
					const name = localizeText(item.name, locale);
					const unavailable = item.isOwned || !item.isAffordable;
					const reason = item.isOwned
						? 'chapter.catalog.owned'
						: !item.isAffordable
							? 'chapter.catalog.unaffordable'
							: null;
					return (
						<li key={item.itemId} className="min-w-0 rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface-muted) p-3">
							<div className="flex items-start justify-between gap-2">
								<h3 className="min-w-0 break-words font-semibold text-(--color-ink)">{name}</h3>
								<Badge>{t('chapter.catalog.price', { amount: item.price, currency })}</Badge>
							</div>
							<p className="mt-2 text-sm text-(--color-ink-muted)">{localizeText(item.description, locale)}</p>
							{browseOnly ? null : (
								<Button
									className="mt-3 w-full"
									onClick={() => onPropose(item.itemId)}
									disabled={isBusy || isReadOnly || unavailable}
									aria-label={t('chapter.catalog.proposeNamed', { name })}
								>
									{isBusy ? t('chapter.catalog.proposing') : t('chapter.catalog.propose')}
								</Button>
							)}
							{reason ? <p className="mt-2 text-xs text-(--color-ink-muted)">{t(reason)}</p> : null}
						</li>
					);
				})}
			</ul>

			<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
				{canFinish && !browseOnly ? (
					<Button className="w-full sm:w-auto" onClick={onRequestFinish} disabled={isBusy || isReadOnly}>
						{t('chapter.catalog.requestFinish')}
					</Button>
				) : null}
				<Button variant="secondary" className="w-full sm:w-auto" onClick={onReturnToReveal} disabled={isBusy}>
					{t(browseOnly ? 'chapter.catalog.returnToArrival' : 'chapter.catalog.returnToReveal')}
				</Button>
			</div>
		</Card>
	);
}
