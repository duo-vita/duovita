import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, Card, CardTitle } from '@duovita/ui';
import {
	chapterTranslationKeys,
	localizeText,
	type ChapterLocale,
	type ChapterRoomItem
} from './types';

interface ChapterRoomProps {
	readonly locale: ChapterLocale;
	readonly items: readonly ChapterRoomItem[];
	readonly scene?: ReactNode;
	readonly isSceneUnavailable?: boolean;
}

export function ChapterRoom({
	locale,
	items,
	scene,
	isSceneUnavailable = false
}: ChapterRoomProps) {
	const { t } = useTranslation();
	const keys = chapterTranslationKeys.room;

	return (
		<Card className="space-y-4">
			<figure>
				<div className="flex items-center justify-between gap-3">
					<CardTitle>{t(keys.title)}</CardTitle>
				</div>

				<div
					className="mt-3 aspect-video w-full overflow-hidden rounded-(--radius-md) border border-(--color-line) bg-(--color-surface-muted)"
					aria-label={t(keys.sceneLabel)}
				>
					{scene && !isSceneUnavailable ? scene : <div className="size-full" aria-hidden="true" />}
				</div>
				<figcaption className="mt-2 text-sm text-(--color-ink-muted)">{t(keys.sceneLabel)}</figcaption>
			</figure>

			{isSceneUnavailable ? (
				<Alert tone="info" role="status">
					<AlertDescription>{t(keys.sceneUnavailable)}</AlertDescription>
				</Alert>
			) : null}

			<section aria-labelledby="chapter-inventory-title">
				<h3 id="chapter-inventory-title" className="text-sm font-semibold text-(--color-ink)">
					{t(keys.inventory)}
				</h3>
				{items.length === 0 ? (
					<p className="mt-2 text-sm text-(--color-ink-muted)">{t(keys.empty)}</p>
				) : (
					<ul className="mt-2 grid gap-2 sm:grid-cols-2">
						{items.map((item) => (
							<li
								key={item.itemId}
								className="rounded-(--radius-md) border border-(--color-line) bg-(--color-surface-muted) px-3 py-2 text-sm text-(--color-ink)"
							>
								{localizeText(item.name, locale)}
							</li>
						))}
					</ul>
				)}
			</section>
		</Card>
	);
}
