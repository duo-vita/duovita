import { useTranslation } from 'react-i18next';
import { Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import {
	chapterTranslationKeys,
	commonWishItemIds,
	localizeText,
	type ChapterCatalogItem,
	type ChapterLocale,
	type RevealedWishList
} from './types';

type WishRevealState =
	| {
			readonly kind: 'waiting';
			readonly partnerReady: boolean;
		}
	| {
			readonly kind: 'revealed';
			readonly self: RevealedWishList;
			readonly partner: RevealedWishList;
		};

interface WishRevealProps {
	readonly locale: ChapterLocale;
	readonly items: readonly ChapterCatalogItem[];
	readonly state: WishRevealState;
	readonly isReadOnly?: boolean;
	readonly isBusy?: boolean;
	readonly onChooseProposal: () => void;
	readonly onEdit?: () => void;
	readonly onWithdraw?: () => void;
}

export function WishReveal({
	locale,
	items,
	state,
	isReadOnly = false,
	isBusy = false,
	onChooseProposal,
	onEdit,
	onWithdraw
}: WishRevealProps) {
	const { t } = useTranslation();
	const keys = chapterTranslationKeys.reveal;
	const itemById = new Map(items.map((item) => [item.itemId, item]));

	if (state.kind === 'waiting') {
		return (
			<Card role="status">
				<CardTitle>{t(keys.waitingTitle)}</CardTitle>
				<CardDescription>{t(keys.waitingBody)}</CardDescription>
				<Badge tone="neutral" className="mt-4">
					{state.partnerReady ? t(keys.partnerReady) : t(keys.partnerChoosing)}
				</Badge>
				{onEdit || onWithdraw ? (
					<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
						{onEdit ? <Button variant="secondary" onClick={onEdit} disabled={isReadOnly || isBusy}>{t('chapter.reveal.edit')}</Button> : null}
						{onWithdraw ? <Button variant="ghost" onClick={onWithdraw} disabled={isReadOnly || isBusy}>{t('chapter.reveal.withdraw')}</Button> : null}
					</div>
				) : null}
			</Card>
		);
	}

	const commonIds = new Set(commonWishItemIds(state.self, state.partner));

	return (
		<Card>
			<h2 className="text-lg font-semibold tracking-tight text-(--color-ink)">
				{t(keys.title)}
			</h2>
			<CardDescription>{t(keys.privacy)}</CardDescription>

			<div className="mt-4 grid gap-3 sm:grid-cols-2">
				{[state.self, state.partner].map((list) => (
					<section key={list.participantId} aria-labelledby={`wish-list-${list.participantId}`} className="min-w-0 rounded-(--radius-lg) border border-(--color-line) p-4">
						<h3 id={`wish-list-${list.participantId}`} className="font-semibold text-(--color-ink)">
							{t(list.isSelf ? keys.yours : keys.partner)}
							<span className="block text-sm font-normal text-(--color-ink-muted)">
								{localizeText(list.displayName, locale)}
							</span>
						</h3>
						{list.reserveBudget ? (
							<p className="mt-3 text-sm text-(--color-ink)">{t(keys.reserved)}</p>
						) : (
							<ul className="mt-3 space-y-2">
								{list.itemIds.map((itemId) => {
									const item = itemById.get(itemId);
									if (!item) return null;
									return (
										<li key={itemId} className="flex flex-wrap items-center justify-between gap-2 text-sm">
											<span className="min-w-0 break-words text-(--color-ink)">{localizeText(item.name, locale)}</span>
											{commonIds.has(itemId) ? <Badge tone="success">{t(keys.inCommon)}</Badge> : null}
										</li>
									);
								})}
							</ul>
						)}
					</section>
				))}
			</div>

			<Button className="mt-4 w-full sm:w-auto" onClick={onChooseProposal} disabled={isReadOnly}>
				{t(keys.chooseProposal)}
			</Button>
		</Card>
	);
}
