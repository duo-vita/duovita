import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { useNavigate, useParams } from 'react-router-dom';
import type { ChapterCatalogItemView, ChapterView } from '@duovita/api-client';
import { Alert, AlertDescription, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import {
	useAgreeChapterFinish,
	useBlockChapter,
	useConfirmChapterProposal,
	useDeclineChapterProposal,
	useExitChapter,
	useProposeChapterPurchase,
	useRequestChapterFinish,
	useSubmitChapterWishes,
	useSuggestChapterAlternative,
	useWithdrawChapterFinish,
	useWithdrawChapterProposal,
	useWithdrawChapterWishes
} from '../api/mutations';
import { Arrival } from '../components/chapter/Arrival';
import { ChapterCatalog } from '../components/chapter/ChapterCatalog';
import { ChapterMessagesPanel } from '../components/chapter/messages/ChapterMessagesPanel';
import { ChapterRoom } from '../components/chapter/ChapterRoom';
import { ChapterShell } from '../components/chapter/ChapterShell';
import { FinishRecap } from '../components/chapter/FinishRecap';
import { ProposalCard } from '../components/chapter/ProposalCard';
import { WishList } from '../components/chapter/WishList';
import { WishReveal } from '../components/chapter/WishReveal';
import type {
	ChapterCatalogItem,
	ChapterLocale,
	ChapterParticipant,
	ChapterProposal,
	ChapterRecap,
	ChapterStage,
	WishDraft,
	WishReason
} from '../components/chapter/types';
import { localizeText } from '../components/chapter/types';
import { ErrorState } from '../components/feedback/ErrorState';
import { LoadingBlock } from '../components/feedback/LoadingBlock';
import { PageHeader } from '../components/layout/PageHeader';
import { ApartmentGame } from '../components/world/ApartmentGame';
import { useChapterState } from '../hooks/useChapterState';
import { isApiError } from '../lib/problem';
import { useDocumentTitle } from '../lib/useDocumentTitle';
import { ChapterCompletePage } from './ChapterCompletePage';

function localized(t: TFunction, key: string) {
	return { ru: t(key, { lng: 'ru' }), en: t(key, { lng: 'en' }) };
}

function wishReasons(reasons: Readonly<Record<string, string>>): Readonly<Record<string, WishReason | undefined>> {
	const allowed: ReadonlySet<string> = new Set(['comfort', 'fun-together', 'practical', 'i-like-it', 'save-for-later']);
	return Object.fromEntries(Object.entries(reasons).filter(([, reason]) => allowed.has(reason))) as Readonly<Record<string, WishReason | undefined>>;
}

function toCatalogItem(
	item: ChapterCatalogItemView,
	balance: number,
	inventoryIds: ReadonlySet<string>
): ChapterCatalogItem {
	return {
		itemId: item.itemId,
		name: item.name,
		description: item.description,
		price: item.price,
		isReserve: item.itemId === 'reserve',
		isAffordable: item.price <= balance,
		isOwned: inventoryIds.has(item.itemId)
	};
}

function participantsFor(
	chapter: ChapterView,
	t: TFunction
): ChapterParticipant[] {
	return chapter.participants.map((participant) => {
		const self = participant.userName === chapter.self.userName;
		const hasSubmitted = self
			? chapter.self.wish?.status === 'submitted' || chapter.self.wish?.status === 'revealed'
			: chapter.partner?.hasSubmittedWishes === true;
		return {
			participantId: participant.participantId,
			displayName: participant.displayName,
			isSelf: self,
			readiness: hasSubmitted ? 'ready' : self ? 'choosing' : 'arrived',
			readinessLabel: localized(t, hasSubmitted ? 'chapter.participant.ready' : self ? 'chapter.participant.choosing' : 'chapter.participant.arrived')
		};
	});
}

export function FirstHomeChapterPage() {
	const { chapterId = '' } = useParams();
	const { t, i18n } = useTranslation();
	const navigate = useNavigate();
	const locale: ChapterLocale = i18n.language.startsWith('ru') ? 'ru' : 'en';
	const { chapter, connection } = useChapterState(chapterId);
	const submitWishes = useSubmitChapterWishes(chapterId);
	const withdrawWishes = useWithdrawChapterWishes(chapterId);
	const propose = useProposeChapterPurchase(chapterId);
	const confirmProposal = useConfirmChapterProposal(chapterId);
	const declineProposal = useDeclineChapterProposal(chapterId);
	const withdrawProposal = useWithdrawChapterProposal(chapterId);
	const suggestAlternative = useSuggestChapterAlternative(chapterId);
	const requestFinish = useRequestChapterFinish(chapterId);
	const agreeFinish = useAgreeChapterFinish(chapterId);
	const withdrawFinish = useWithdrawChapterFinish(chapterId);
	const exit = useExitChapter(chapterId);
	const block = useBlockChapter(chapterId);
	const [showWishes, setShowWishes] = useState(false);
	const [showCatalog, setShowCatalog] = useState(false);
	const [paused, setPaused] = useState(false);
	const [draft, setDraft] = useState<WishDraft>({ itemIds: [], reserveBudget: false, reasons: {} });
	const roomRef = useRef<HTMLDivElement>(null);
	const mutations = [
		submitWishes,
		withdrawWishes,
		propose,
		confirmProposal,
		declineProposal,
		withdrawProposal,
		suggestAlternative,
		requestFinish,
		agreeFinish,
		withdrawFinish,
		exit,
		block
	];
	const mutationError = mutations.find((mutation) => mutation.isError)?.error;
	const isBusy = mutations.some((mutation) => mutation.isPending) || chapter.isFetching;
	const readOnly = connection !== 'connected' || paused;
	useDocumentTitle('chapter.metaTitle');

	useEffect(() => {
		const ownWish = chapter.data?.self.wish;
		if (!ownWish || ownWish.status === 'submitted' || ownWish.status === 'revealed') return;
		setDraft({
			itemIds: ownWish.selectionIds,
			reserveBudget: ownWish.reserveBudget,
			reasons: wishReasons(ownWish.reasons)
		});
	}, [chapter.data?.self.wish]);

	const inventoryIds = useMemo(
		() => new Set(chapter.data?.inventory.map((item) => item.itemId) ?? []),
		[chapter.data?.inventory]
	);
	const catalog = useMemo(
		() => chapter.data?.catalog
			.map((item) => toCatalogItem(item, chapter.data?.balance ?? 0, inventoryIds))
			.sort((left, right) => left.itemId === 'reserve' ? 1 : right.itemId === 'reserve' ? -1 : 0) ?? [],
		[chapter.data, inventoryIds]
	);

	if (chapter.isPending) return <LoadingBlock labelKey="app.loading" />;

	if (chapter.isError) {
		if (isApiError(chapter.error) && chapter.error.status === 403) {
			return (
				<div className="mx-auto max-w-xl">
					<PageHeader title={t('chapter.accessDeniedTitle')} />
					<Alert tone="danger">
						<AlertDescription>{t('chapter.accessDeniedBody')}</AlertDescription>
						<Button variant="secondary" className="mt-3" onClick={() => navigate('/')}>
							{t('app.backHome')}
						</Button>
					</Alert>
				</div>
			);
		}
		if (isApiError(chapter.error) && chapter.error.status === 404) {
			return (
				<div className="mx-auto max-w-xl">
					<PageHeader title={t('chapter.unavailableTitle')} />
					<Alert tone="info">
						<AlertDescription>{t('chapter.unavailableBody')}</AlertDescription>
						<Button variant="secondary" className="mt-3" onClick={() => void chapter.refetch()}>
							{t('chapter.refresh')}
						</Button>
					</Alert>
				</div>
			);
		}
		return (
			<div className="mx-auto max-w-xl">
				<PageHeader title={t('chapter.title')} />
				<ErrorState error={chapter.error} onRetry={() => void chapter.refetch()} />
			</div>
		);
	}

	const view = chapter.data;
	if (view.lifecycle === 'completed') return <ChapterCompletePage chapter={view} locale={locale} />;
	if (view.lifecycle === 'ended') return <EndedInline onHome={() => navigate('/', { replace: true })} />;

	const participants = participantsFor(view, t);
	const participantsByUserName = Object.fromEntries(
		view.participants.map((participant) => [
			participant.userName,
			{
				name: localizeText(participant.displayName, locale),
				isSelf: participant.userName === view.self.userName
			}
		])
	);
	const ownWishSubmitted = view.self.wish?.status === 'submitted' || view.self.wish?.status === 'revealed';
	const revealed = view.revealedWishes.length >= 2;
	const pendingProposal = view.proposals.find((entry) => entry.status === 'pending');
	const pendingFinish = view.finishRequest?.status === 'pending' ? view.finishRequest : null;
	const selfParticipant = view.participants.find((entry) => entry.userName === view.self.userName);
	const roomItems = view.inventory.map((inventory) => {
		const item = view.catalog.find((entry) => entry.itemId === inventory.itemId);
		return {
			itemId: inventory.itemId,
			name: item?.name ?? { ru: inventory.itemId, en: inventory.itemId },
			placement: item?.scenePosition ?? undefined
		};
	});

	let stage: ChapterStage;
	let stageLabelKey: string;
	let action: ReactNode;

	const can = (actionName: string) => view.self.validActions.includes(actionName);
	const versionInput = { expectedVersion: view.version };

	if (paused) {
		stage = ownWishSubmitted && !revealed ? 'waiting' : showWishes ? 'wishes' : 'arrival';
		stageLabelKey = 'chapter.paused.stage';
		action = <PausedAction onReturn={() => setPaused(false)} />;
	} else if (pendingProposal) {
		stage = 'decision';
		stageLabelKey = 'chapter.stages.decision';
		const item = catalog.find((entry) => entry.itemId === pendingProposal.itemId);
		if (item) {
			const proposerParticipant = view.participants.find((participant) => participant.userName === pendingProposal.proposedBy);
			const proposer = participants.find((entry) => entry.participantId === proposerParticipant?.participantId) ?? participants[0];
			const proposal: ChapterProposal = {
				proposalId: pendingProposal.proposalId,
				item,
				proposer,
				isCurrentUserProposer: pendingProposal.proposedBy === view.self.userName,
				quantity: 1,
				currentBalance: view.balance,
				projectedBalance: view.balance - pendingProposal.totalCost,
				currency: view.currency,
				isStale: pendingProposal.expectedWorldVersion + 1 !== view.version
			};
			action = (
				<ProposalCard
					locale={locale}
					proposal={proposal}
					isBusy={isBusy}
					isReadOnly={readOnly}
					onConfirm={() => can('confirm-proposal') && confirmProposal.mutate({ proposalId: proposal.proposalId, ...versionInput })}
					onDecline={() => can('decline-proposal') && declineProposal.mutate({ proposalId: proposal.proposalId, ...versionInput })}
					onSuggestAnother={() => can('suggest-alternative') && suggestAlternative.mutate({ proposalId: proposal.proposalId, ...versionInput }, { onSuccess: () => setShowCatalog(true) })}
					onWithdraw={() => can('withdraw-proposal') && withdrawProposal.mutate({ proposalId: proposal.proposalId, ...versionInput })}
					onRefresh={() => void chapter.refetch()}
				/>
			);
		} else {
			action = <ErrorState error={new Error('proposal item unavailable')} onRetry={() => void chapter.refetch()} />;
		}
	} else if (pendingFinish) {
		stage = 'finish';
		stageLabelKey = 'chapter.stages.finish';
		const recap: ChapterRecap = {
			purchasedItems: roomItems,
			remainingBalance: view.balance,
			currency: view.currency,
			agreement: pendingFinish.requestedByParticipantId === selfParticipant?.participantId ? 'requested-by-you' : 'requested-by-partner',
			isStale: pendingFinish.recapVersion + 1 !== view.version
		};
		action = (
			<FinishRecap
				locale={locale}
				recap={recap}
				isBusy={isBusy}
				isReadOnly={readOnly}
				canRequest={can('request-finish')}
				canAgree={can('agree-finish')}
				canReturn={can('withdraw-finish') || can('agree-finish')}
				onRequest={() => undefined}
				onAgree={() => agreeFinish.mutate(versionInput)}
				onReturnToDecisions={() => withdrawFinish.mutate(versionInput, { onSuccess: () => setShowCatalog(true) })}
				onRefresh={() => void chapter.refetch()}
			/>
		);
	} else if (ownWishSubmitted && !revealed) {
		stage = 'waiting';
		stageLabelKey = 'chapter.stages.waiting';
		action = (
			<WishReveal
				locale={locale}
				items={catalog}
				state={{ kind: 'waiting', partnerReady: view.partner?.hasSubmittedWishes === true }}
				isReadOnly={readOnly}
				isBusy={isBusy}
				onChooseProposal={() => undefined}
				onEdit={() => {
					setDraft({
						itemIds: view.self.wish?.selectionIds ?? [],
						reserveBudget: view.self.wish?.reserveBudget ?? false,
						reasons: wishReasons(view.self.wish?.reasons ?? {})
					});
					withdrawWishes.mutate(versionInput, { onSuccess: () => setShowWishes(true) });
				}}
				onWithdraw={() => withdrawWishes.mutate(versionInput)}
			/>
		);
	} else if (showCatalog && !revealed) {
		stage = 'arrival';
		stageLabelKey = 'chapter.stages.arrival';
		action = (
			<ChapterCatalog
				locale={locale}
				items={catalog}
				currency={view.currency}
				browseOnly
				isBusy={isBusy}
				isReadOnly={readOnly}
				canFinish={false}
				onPropose={() => undefined}
				onRequestFinish={() => undefined}
				onReturnToReveal={() => setShowCatalog(false)}
			/>
		);
	} else if (revealed && showCatalog) {
		stage = 'decision';
		stageLabelKey = 'chapter.stages.decision';
		action = (
			<ChapterCatalog
				locale={locale}
				items={catalog}
				currency={view.currency}
				isBusy={isBusy}
				isReadOnly={readOnly}
				canFinish={can('request-finish')}
				onPropose={(itemId) => can('propose') && propose.mutate({ itemId, ...versionInput })}
				onRequestFinish={() => can('request-finish') && requestFinish.mutate(versionInput)}
				onReturnToReveal={() => setShowCatalog(false)}
			/>
		);
	} else if (revealed) {
		stage = 'reveal';
		stageLabelKey = 'chapter.stages.reveal';
		const selfWish = view.revealedWishes.find((wish) => wish.participantId === selfParticipant?.participantId);
		const partnerWish = view.revealedWishes.find((wish) => wish.participantId !== selfParticipant?.participantId);
		if (!selfWish || !partnerWish) {
			action = <ErrorState error={new Error('incomplete reveal')} onRetry={() => void chapter.refetch()} />;
		} else {
			action = (
				<WishReveal
					locale={locale}
					items={catalog}
					state={{
						kind: 'revealed',
						self: {
							participantId: selfWish.participantId,
							displayName: selfParticipant?.displayName ?? { ru: view.self.userName, en: view.self.userName },
							itemIds: selfWish.selectionIds,
							reserveBudget: selfWish.reserveBudget,
							reasons: wishReasons(selfWish.reasons),
							isSelf: true
						},
						partner: {
							participantId: partnerWish.participantId,
							displayName: view.participants.find((participant) => participant.participantId === partnerWish.participantId)?.displayName ?? { ru: view.partner?.userName ?? '', en: view.partner?.userName ?? '' },
							itemIds: partnerWish.selectionIds,
							reserveBudget: partnerWish.reserveBudget,
							reasons: wishReasons(partnerWish.reasons),
							isSelf: false
						}
					}}
					isReadOnly={readOnly}
					onChooseProposal={() => setShowCatalog(true)}
				/>
			);
		}
	} else if (showWishes || view.self.wish) {
		stage = 'wishes';
		stageLabelKey = 'chapter.stages.wishes';
		action = (
			<WishList
				locale={locale}
				items={catalog}
				draft={draft}
				currency={view.currency}
				isBusy={isBusy}
				isReadOnly={readOnly}
				onDraftChange={setDraft}
				onSubmit={() => can('submit-wishes') && submitWishes.mutate({
					selectionIds: [...draft.itemIds],
					reserveBudget: draft.reserveBudget,
					reasons: Object.fromEntries(Object.entries(draft.reasons).filter((entry) => entry[1] !== undefined)) as Record<string, string>,
					expectedVersion: view.version,
					draftVersion: (view.self.wish?.draftVersion ?? 0) + 1
				})}
				onNotReady={() => setShowWishes(false)}
				onPause={() => setPaused(true)}
			/>
		);
	} else {
		stage = 'arrival';
		stageLabelKey = 'chapter.stages.arrival';
		action = (
			<Arrival
				isReadOnly={readOnly}
				onChoose={() => setShowWishes(true)}
				onExploreRoom={() => roomRef.current?.focus()}
				onBrowseCatalog={() => setShowCatalog(true)}
			/>
		);
	}

	return (
		<>
			<ChapterShell
				locale={locale}
				stage={stage}
				stageLabel={t(stageLabelKey)}
				balance={view.balance}
				currency={view.currency}
				participants={participants}
				connection={connection}
				action={action}
				room={
					<div ref={roomRef} id="chapter-room" tabIndex={-1} className="rounded-(--radius-lg) outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)">
						<ChapterRoom
							locale={locale}
							items={roomItems}
							scene={<ApartmentGame mode="chapter" chapterInventory={view.inventory.map((entry) => entry.itemId)} />}
						/>
					</div>
				}
				support={
					<>
						{mutationError ? <ErrorState error={mutationError} onRetry={() => void chapter.refetch()} /> : null}
						<ChapterMessagesPanel
							chapterId={chapterId}
							locale={locale}
							participantsByUserName={participantsByUserName}
							chapterVersion={view.version}
							isReadOnly={readOnly}
							isBusy={isBusy}
						/>
					</>
				}
				focusVersion={`${view.version}-${stage}`}
				isBusy={isBusy}
				canBlock={can('block')}
				onBlockConfirmed={() => can('block') && block.mutate(versionInput)}
				onRefresh={() => void chapter.refetch()}
				onPause={() => setPaused(true)}
				onLeaveConfirmed={() => can('exit') && exit.mutate(versionInput, {
					onSuccess: () => navigate(`/chapters/${chapterId}/ended`, { replace: true })
				})}
			/>
			<p className="sr-only" role="status" aria-live="polite">
				{mutations.some((mutation) => mutation.isPending) ? t('chapter.checkingResult') : ''}
			</p>
		</>
	);
}

function PausedAction({ onReturn }: { onReturn: () => void }) {
	const { t } = useTranslation();
	return (
		<Card>
			<CardTitle>{t('chapter.paused.title')}</CardTitle>
			<CardDescription>{t('chapter.paused.body')}</CardDescription>
			<Button className="mt-4 w-full" onClick={onReturn}>{t('chapter.paused.return')}</Button>
		</Card>
	);
}

function EndedInline({ onHome }: { onHome: () => void }) {
	const { t } = useTranslation();
	return (
		<Card className="mx-auto max-w-xl">
			<CardTitle>{t('chapter.ended.title')}</CardTitle>
			<CardDescription>{t('chapter.ended.body')}</CardDescription>
			<Button className="mt-4" onClick={onHome}>{t('chapter.ended.home')}</Button>
		</Card>
	);
}
