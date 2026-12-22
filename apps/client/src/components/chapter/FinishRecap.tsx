import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button, Card, CardTitle } from '@duovita/ui';
import {
	chapterTranslationKeys,
	localizeText,
	type ChapterLocale,
	type ChapterRecap
} from './types';

interface FinishRecapProps {
	readonly locale: ChapterLocale;
	readonly recap: ChapterRecap;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
	readonly canRequest: boolean;
	readonly canAgree: boolean;
	readonly canReturn: boolean;
	readonly onRequest: () => void;
	readonly onAgree: () => void;
	readonly onReturnToDecisions: () => void;
	readonly onRefresh: () => void;
}

export function FinishRecap({
	locale,
	recap,
	isBusy = false,
	isReadOnly = false,
	canRequest,
	canAgree,
	canReturn,
	onRequest,
	onAgree,
	onReturnToDecisions,
	onRefresh
}: FinishRecapProps) {
	const { t } = useTranslation();
	const keys = chapterTranslationKeys.finish;
	const disabled = isBusy || isReadOnly || recap.isStale;

	return (
		<Card>
			<CardTitle>{t(keys.title)}</CardTitle>

			{recap.isStale ? (
				<Alert tone="info" className="mt-4">
					<AlertTitle>{t(keys.staleTitle)}</AlertTitle>
					<AlertDescription>{t(keys.staleBody)}</AlertDescription>
					<Button variant="secondary" className="mt-3" onClick={onRefresh} disabled={isBusy}>
						{t(keys.refresh)}
					</Button>
				</Alert>
			) : null}

			<section className="mt-4" aria-labelledby="finish-purchases-title">
				<h3 id="finish-purchases-title" className="text-sm font-semibold text-(--color-ink)">
					{t(keys.purchases)}
				</h3>
				{recap.purchasedItems.length === 0 ? (
					<p className="mt-2 text-sm text-(--color-ink-muted)">{t(keys.noPurchases)}</p>
				) : (
					<ul className="mt-2 space-y-2">
						{recap.purchasedItems.map((item) => (
							<li key={item.itemId} className="text-sm text-(--color-ink)">
								{localizeText(item.name, locale)}
							</li>
						))}
					</ul>
				)}
			</section>

			<p className="mt-4 font-medium text-(--color-ink)">
				{t(keys.saved, { amount: recap.remainingBalance, currency: recap.currency })}
			</p>

			<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
				{recap.agreement === 'not-requested' ? (
					<Button className="w-full sm:w-auto" onClick={onRequest} disabled={disabled || !canRequest}>
						{isBusy ? t(keys.checking) : t(keys.request)}
					</Button>
				) : null}
				{recap.agreement === 'requested-by-partner' ? (
					<Button className="w-full sm:w-auto" onClick={onAgree} disabled={disabled || !canAgree}>
						{isBusy ? t(keys.checking) : t(keys.agree)}
					</Button>
				) : null}
				{recap.agreement === 'requested-by-you' ? (
					<p className="text-sm text-(--color-ink-muted)" role="status">{t(keys.requested)}</p>
				) : null}
				<Button variant="secondary" className="w-full sm:w-auto" onClick={onReturnToDecisions} disabled={disabled || !canReturn}>
					{t(keys.return)}
				</Button>
			</div>
		</Card>
	);
}
