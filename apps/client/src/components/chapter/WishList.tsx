import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import {
	WISH_REASON_IDS,
	canToggleWishItem,
	chapterTranslationKeys,
	isWishDraftSubmittable,
	localizeText,
	setWishReason,
	toggleReserveBudget,
	toggleWishItem,
	type ChapterCatalogItem,
	type ChapterLocale,
	type WishDraft,
	type WishReason
} from './types';

interface WishListProps {
	readonly locale: ChapterLocale;
	readonly items: readonly ChapterCatalogItem[];
	readonly draft: WishDraft;
	readonly currency: string;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
	readonly onDraftChange: (draft: WishDraft) => void;
	readonly onSubmit: () => void;
	readonly onNotReady: () => void;
	readonly onPause: () => void;
}

const reasonKey: Record<WishReason, (typeof chapterTranslationKeys.wishes)[keyof typeof chapterTranslationKeys.wishes]> = {
	comfort: chapterTranslationKeys.wishes.reasonComfort,
	'fun-together': chapterTranslationKeys.wishes.reasonFunTogether,
	practical: chapterTranslationKeys.wishes.reasonPractical,
	'i-like-it': chapterTranslationKeys.wishes.reasonILikeIt,
	'save-for-later': chapterTranslationKeys.wishes.reasonSaveForLater
};

export function WishList({
	locale,
	items,
	draft,
	currency,
	isBusy = false,
	isReadOnly = false,
	onDraftChange,
	onSubmit,
	onNotReady,
	onPause
}: WishListProps) {
	const { t } = useTranslation();
	const keys = chapterTranslationKeys.wishes;
	const reserve = useMemo(() => items.find((item) => item.isReserve), [items]);
	const purchasableItems = useMemo(() => items.filter((item) => !item.isReserve), [items]);
	const disabled = isBusy || isReadOnly;

	function toggleItem(itemId: string): void {
		onDraftChange(toggleWishItem(draft, itemId));
	}

	return (
		<Card>
			<div className="flex flex-wrap items-start justify-between gap-2">
				<div>
					<CardTitle>{t(keys.title)}</CardTitle>
					<CardDescription>{t(keys.privacy)}</CardDescription>
				</div>
				<Badge tone="brand">{t(keys.draft)}</Badge>
			</div>

			<fieldset className="mt-4" disabled={disabled}>
				<legend className="text-sm font-medium text-(--color-ink)">
					{t(keys.selectedCount, { count: draft.reserveBudget ? 1 : draft.itemIds.length, maximum: 2 })}
				</legend>
				<div className="mt-3 grid gap-3 sm:grid-cols-2">
					{purchasableItems.map((item) => {
						const selected = draft.itemIds.includes(item.itemId);
						const selectDisabled = disabled || !canToggleWishItem(draft, item.itemId);
						const currentReason = draft.reasons[item.itemId];
						const name = localizeText(item.name, locale);
						return (
							<div
								key={item.itemId}
								data-selected={selected}
								className="min-w-0 rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-3 data-[selected=true]:border-(--color-brand) data-[selected=true]:bg-(--color-brand-soft)"
							>
								<button
									type="button"
									aria-pressed={selected}
									aria-label={t(selected ? keys.deselectItem : keys.selectItem, { name })}
									disabled={selectDisabled}
									onClick={() => toggleItem(item.itemId)}
									className="min-h-11 w-full rounded-(--radius-md) text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60"
								>
									<span className="block break-words font-semibold text-(--color-ink)">{name}</span>
									<span className="mt-1 block break-words text-sm text-(--color-ink-muted)">
										{localizeText(item.description, locale)}
									</span>
									<span className="mt-2 block text-sm font-medium text-(--color-ink)">
										{t(keys.price, { amount: item.price, currency })}
									</span>
								</button>

								{selected ? (
									<div className="mt-3" aria-label={t(keys.reasons, { name })}>
										<p className="text-xs font-medium text-(--color-ink-muted)">{t(keys.reasons, { name })}</p>
										<div className="mt-2 flex flex-wrap gap-2">
											{WISH_REASON_IDS.map((reason) => (
												<button
													key={reason}
													type="button"
													aria-pressed={currentReason === reason}
													aria-label={t(keys.selectReason, { reason: t(reasonKey[reason]), name })}
													onClick={() => onDraftChange(setWishReason(draft, item.itemId, currentReason === reason ? undefined : reason))}
													className="min-h-11 rounded-full border border-(--color-line) bg-(--color-surface) px-3 text-xs font-semibold text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 data-[selected=true]:border-(--color-brand) data-[selected=true]:bg-(--color-brand-soft)"
													data-selected={currentReason === reason}
												>
													{t(reasonKey[reason])}
												</button>
											))}
										</div>
									</div>
								) : null}
							</div>
						);
					})}

					{reserve ? (
						<button
							type="button"
							aria-pressed={draft.reserveBudget}
							onClick={() => onDraftChange(toggleReserveBudget(draft))}
							disabled={disabled}
							data-selected={draft.reserveBudget}
							className="min-h-11 w-full rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-4 text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-60 data-[selected=true]:border-(--color-brand) data-[selected=true]:bg-(--color-brand-soft)"
						>
							<span className="block font-semibold text-(--color-ink)">{t(keys.reserve)}</span>
							<span className="mt-1 block text-sm text-(--color-ink-muted)">{t(keys.reserveDescription)}</span>
						</button>
					) : null}
				</div>
			</fieldset>

			<p className="mt-4 text-sm text-(--color-ink-muted)">{t(keys.submitHint)}</p>
			<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
				<Button className="w-full sm:w-auto" onClick={onSubmit} disabled={disabled || !isWishDraftSubmittable(draft)}>
					{isBusy ? t(keys.submitting) : t(keys.submit)}
				</Button>
				<Button variant="secondary" className="w-full sm:w-auto" onClick={onNotReady} disabled={disabled}>
					{t(keys.notReady)}
				</Button>
				<Button variant="ghost" className="w-full sm:w-auto" onClick={onPause} disabled={disabled}>
					{t(keys.pause)}
				</Button>
			</div>
		</Card>
	);
}
