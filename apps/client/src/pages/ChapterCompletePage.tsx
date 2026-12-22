import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import type { ChapterView } from '@duovita/api-client';
import { Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { ChapterRoom } from '../components/chapter/ChapterRoom';
import { localizeText, type ChapterLocale } from '../components/chapter/types';
import { ApartmentGame } from '../components/world/ApartmentGame';

interface ChapterCompletePageProps {
	readonly chapter: ChapterView;
	readonly locale: ChapterLocale;
}

export function ChapterCompletePage({ chapter, locale }: ChapterCompletePageProps) {
	const { t } = useTranslation();
	const navigate = useNavigate();
	const headingRef = useRef<HTMLHeadingElement>(null);
	const [feedback, setFeedback] = useState<'again' | 'not-now' | 'skip' | null>(null);
	const inventoryIds = chapter.inventory.map((item) => item.itemId);
	const inventory = chapter.inventory.map((item) => {
		const catalogItem = chapter.catalog.find((entry) => entry.itemId === item.itemId);
		return {
			itemId: item.itemId,
			name: catalogItem?.name ?? { ru: item.itemId, en: item.itemId },
			placement: catalogItem?.scenePosition ?? undefined
		};
	});
	const savingsOnly = inventory.length === 0;

	useEffect(() => {
		headingRef.current?.focus();
	}, []);

	return (
		<div className="mx-auto w-full max-w-5xl space-y-4 px-4 py-4 sm:px-6">
			<Card>
				<div className="flex flex-wrap items-start justify-between gap-3">
					<div>
						<Badge tone="success">{t('chapter.complete.badge')}</Badge>
						<h1 ref={headingRef} tabIndex={-1} className="mt-2 text-2xl font-semibold tracking-tight text-(--color-ink) outline-none">{t('chapter.complete.title')}</h1>
						<CardDescription className="mt-2">{t('chapter.complete.narrator')}</CardDescription>
					</div>
					<Button variant="secondary" onClick={() => navigate('/')}>{t('chapter.complete.exit')}</Button>
				</div>
			</Card>

			<ChapterRoom
				locale={locale}
				items={inventory}
				scene={<ApartmentGame mode="chapter" chapterInventory={inventoryIds} />}
			/>

			<Card>
				<CardTitle>{t('chapter.complete.keepsake')}</CardTitle>
				<p className="mt-3 text-sm text-(--color-ink)">
					{localizeText(chapter.keepsake?.title ?? { ru: t('chapter.title', { lng: 'ru' }), en: t('chapter.title', { lng: 'en' }) }, locale)}
				</p>
				<p className="mt-2 font-medium text-(--color-ink)">
					{t('chapter.complete.saved', {
						amount: chapter.keepsake?.balance ?? chapter.balance,
						currency: chapter.currency
					})}
				</p>
				{savingsOnly ? <p className="mt-2 text-sm text-(--color-ink-muted)">{t('chapter.complete.savingsOnly')}</p> : null}
			</Card>

			<Card>
				<CardTitle>{t('chapter.complete.feedbackTitle')}</CardTitle>
				<CardDescription>{t('chapter.complete.feedbackBody')}</CardDescription>
				<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
					{(['again', 'not-now', 'skip'] as const).map((choice) => (
						<Button
							key={choice}
							variant={feedback === choice ? 'primary' : 'secondary'}
							aria-pressed={feedback === choice}
							onClick={() => setFeedback(choice)}
						>
							{t(`chapter.complete.feedback.${choice}`)}
						</Button>
					))}
				</div>
				{feedback ? <p className="mt-3 text-xs text-(--color-ink-muted)" role="status">{t('chapter.complete.feedbackPrivate')}</p> : null}
			</Card>
		</div>
	);
}
