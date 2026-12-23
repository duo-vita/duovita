export type ChapterLocale = 'ru' | 'en';

export type ChapterStage =
	| 'arrival'
	| 'wishes'
	| 'waiting'
	| 'reveal'
	| 'decision'
	| 'finish'
	| 'completed'
	| 'ended';

export type ChapterConnectionState = 'connected' | 'reconnecting' | 'offline';

export type WishReason = 'comfort' | 'fun-together' | 'practical' | 'i-like-it' | 'save-for-later';

export interface LocalizedText {
	readonly ru: string;
	readonly en: string;
}

export interface ChapterParticipant {
	readonly participantId: string;
	readonly displayName: LocalizedText;
	readonly isSelf: boolean;
	readonly readiness: 'not-ready' | 'choosing' | 'ready' | 'arrived';
	readonly readinessLabel: LocalizedText;
}

export interface ChapterCatalogItem {
	readonly itemId: string;
	readonly name: LocalizedText;
	readonly description: LocalizedText;
	readonly price: number;
	readonly isReserve: boolean;
	readonly isAffordable: boolean;
	readonly isOwned: boolean;
}

export interface ChapterRoomItem {
	readonly itemId: string;
	readonly name: LocalizedText;
	readonly placement?: string;
}

export interface WishDraft {
	readonly itemIds: readonly string[];
	readonly reserveBudget: boolean;
	readonly reasons: Readonly<Record<string, WishReason | undefined>>;
}

export interface RevealedWishList {
	readonly participantId: string;
	readonly displayName: LocalizedText;
	readonly itemIds: readonly string[];
	readonly reserveBudget: boolean;
	readonly reasons: Readonly<Record<string, WishReason | undefined>>;
	readonly isSelf: boolean;
}

export interface ChapterProposal {
	readonly proposalId: string;
	readonly item: ChapterCatalogItem;
	readonly proposer: ChapterParticipant;
	readonly isCurrentUserProposer: boolean;
	readonly quantity: 1;
	readonly currentBalance: number;
	readonly projectedBalance: number;
	readonly currency: string;
	readonly isStale: boolean;
}

export interface ChapterRecap {
	readonly purchasedItems: readonly ChapterRoomItem[];
	readonly remainingBalance: number;
	readonly currency: string;
	readonly agreement: 'not-requested' | 'requested-by-you' | 'requested-by-partner' | 'agreed';
	readonly isStale: boolean;
}

export const chapterTranslationKeys = {
	shell: {
		title: 'chapter.title',
		goal: 'chapter.goal',
		balance: 'chapter.balance',
		balanceValue: 'chapter.balanceValue',
		participants: 'chapter.participants',
		you: 'chapter.you',
		partner: 'chapter.partner',
		arrival: 'chapter.arrival',
		stage: 'chapter.stage',
		connected: 'chapter.connected',
		reconnecting: 'chapter.reconnecting',
		offline: 'chapter.offline',
		refresh: 'chapter.refresh',
		action: 'chapter.action'
	},
	safety: {
		menuLabel: 'chapter.safety.menuLabel',
		pause: 'chapter.safety.pause',
		leave: 'chapter.safety.leave',
		leaveTitle: 'chapter.safety.leaveTitle',
		leaveBody: 'chapter.safety.leaveBody',
		confirmLeave: 'chapter.safety.confirmLeave',
		cancel: 'chapter.safety.cancel',
		block: 'chapter.safety.block',
		blockTitle: 'chapter.safety.blockTitle',
		blockBody: 'chapter.safety.blockBody',
		confirmBlock: 'chapter.safety.confirmBlock'
	},
	messages: {
		title: 'chapter.messages.title',
		privacy: 'chapter.messages.privacy',
		listLabel: 'chapter.messages.listLabel',
		empty: 'chapter.messages.empty',
		loadOlder: 'chapter.messages.loadOlder',
		refresh: 'chapter.messages.refresh',
		composerLabel: 'chapter.messages.composerLabel',
		composerPlaceholder: 'chapter.messages.composerPlaceholder',
		send: 'chapter.messages.send',
		sending: 'chapter.messages.sending',
		counter: 'chapter.messages.counter',
		counterOverLimit: 'chapter.messages.counterOverLimit',
		messageFrom: 'chapter.messages.messageFrom',
		reportMessage: 'chapter.messages.reportMessage',
		unavailable: 'chapter.messages.unavailable',
		loading: 'chapter.messages.loading',
		errorValidation: 'chapter.messages.errorValidation',
		errorRateLimited: 'chapter.messages.errorRateLimited',
		errorGeneric: 'chapter.messages.errorGeneric'
	},
	report: {
		openFromPanel: 'chapter.report.openFromPanel',
		title: 'chapter.report.title',
		intro: 'chapter.report.intro',
		reasonLabel: 'chapter.report.reasonLabel',
		reasonHarassment: 'chapter.report.reasonHarassment',
		reasonSexualContent: 'chapter.report.reasonSexualContent',
		reasonViolenceThreat: 'chapter.report.reasonViolenceThreat',
		reasonDoxxing: 'chapter.report.reasonDoxxing',
		reasonSpam: 'chapter.report.reasonSpam',
		reasonOther: 'chapter.report.reasonOther',
		messagesLabel: 'chapter.report.messagesLabel',
		messageRef: 'chapter.report.messageRef',
		submit: 'chapter.report.submit',
		submitting: 'chapter.report.submitting',
		cancel: 'chapter.report.cancel',
		ackTitle: 'chapter.report.ackTitle',
		ackBody: 'chapter.report.ackBody',
		ackClose: 'chapter.report.ackClose',
		errorRateLimited: 'chapter.report.errorRateLimited',
		errorUnavailable: 'chapter.report.errorUnavailable',
		errorGeneric: 'chapter.report.errorGeneric'
	},
	room: {
		title: 'chapter.room.title',
		sceneLabel: 'chapter.room.sceneLabel',
		sceneUnavailable: 'chapter.room.sceneUnavailable',
		inventory: 'chapter.room.inventory',
		empty: 'chapter.room.empty'
	},
	wishes: {
		title: 'chapter.wishes.title',
		privacy: 'chapter.wishes.privacy',
		draft: 'chapter.wishes.draft',
		selectedCount: 'chapter.wishes.selectedCount',
		reserve: 'chapter.wishes.reserve',
		reserveDescription: 'chapter.wishes.reserveDescription',
		reasons: 'chapter.wishes.reasons',
		reasonComfort: 'chapter.wishes.reasonComfort',
		reasonFunTogether: 'chapter.wishes.reasonFunTogether',
		reasonPractical: 'chapter.wishes.reasonPractical',
		reasonILikeIt: 'chapter.wishes.reasonILikeIt',
		reasonSaveForLater: 'chapter.wishes.reasonSaveForLater',
		selectItem: 'chapter.wishes.selectItem',
		deselectItem: 'chapter.wishes.deselectItem',
		selectReason: 'chapter.wishes.selectReason',
		submit: 'chapter.wishes.submit',
		submitting: 'chapter.wishes.submitting',
		notReady: 'chapter.wishes.notReady',
		pause: 'chapter.wishes.pause',
		submitHint: 'chapter.wishes.submitHint',
		price: 'chapter.wishes.price'
	},
	reveal: {
		waitingTitle: 'chapter.reveal.waitingTitle',
		waitingBody: 'chapter.reveal.waitingBody',
		partnerChoosing: 'chapter.reveal.partnerChoosing',
		partnerReady: 'chapter.reveal.partnerReady',
		title: 'chapter.reveal.title',
		privacy: 'chapter.reveal.privacy',
		yours: 'chapter.reveal.yours',
		partner: 'chapter.reveal.partner',
		inCommon: 'chapter.reveal.inCommon',
		reserved: 'chapter.reveal.reserved',
		chooseProposal: 'chapter.reveal.chooseProposal'
	},
	proposal: {
		title: 'chapter.proposal.title',
		proposedBy: 'chapter.proposal.proposedBy',
		youProposed: 'chapter.proposal.youProposed',
		quantity: 'chapter.proposal.quantity',
		currentBalance: 'chapter.proposal.currentBalance',
		projectedBalance: 'chapter.proposal.projectedBalance',
		balanceValue: 'chapter.proposal.balanceValue',
		notSpent: 'chapter.proposal.notSpent',
		confirm: 'chapter.proposal.confirm',
		decline: 'chapter.proposal.decline',
		declineHint: 'chapter.proposal.declineHint',
		suggestAnother: 'chapter.proposal.suggestAnother',
		withdraw: 'chapter.proposal.withdraw',
		sending: 'chapter.proposal.sending',
		staleTitle: 'chapter.proposal.staleTitle',
		staleBody: 'chapter.proposal.staleBody',
		refresh: 'chapter.proposal.refresh'
	},
	finish: {
		title: 'chapter.finish.title',
		purchases: 'chapter.finish.purchases',
		noPurchases: 'chapter.finish.noPurchases',
		saved: 'chapter.finish.saved',
		request: 'chapter.finish.request',
		requested: 'chapter.finish.requested',
		agree: 'chapter.finish.agree',
		return: 'chapter.finish.return',
		checking: 'chapter.finish.checking',
		staleTitle: 'chapter.finish.staleTitle',
		staleBody: 'chapter.finish.staleBody',
		refresh: 'chapter.finish.refresh'
	}
} as const;

type ValueOf<T> = T[keyof T];

export type ChapterTranslationKey = ValueOf<ValueOf<typeof chapterTranslationKeys>>;

export const WISH_REASON_IDS: readonly WishReason[] = [
	'comfort',
	'fun-together',
	'practical',
	'i-like-it',
	'save-for-later'
];

export function localizeText(text: LocalizedText, locale: ChapterLocale): string {
	return text[locale];
}

export function isWishDraftSubmittable(draft: WishDraft): boolean {
	return draft.reserveBudget
		? draft.itemIds.length === 0
		: draft.itemIds.length >= 1 && draft.itemIds.length <= 2 && new Set(draft.itemIds).size === draft.itemIds.length;
}

export function canToggleWishItem(draft: WishDraft, itemId: string): boolean {
	return draft.reserveBudget ? false : draft.itemIds.includes(itemId) || draft.itemIds.length < 2;
}

export function toggleWishItem(draft: WishDraft, itemId: string): WishDraft {
	if (!canToggleWishItem(draft, itemId)) return draft;

	const itemIds = draft.itemIds.includes(itemId)
		? draft.itemIds.filter((selectedId) => selectedId !== itemId)
		: [...draft.itemIds, itemId];
	const reasons = { ...draft.reasons };
	if (!itemIds.includes(itemId)) delete reasons[itemId];

	return { itemIds, reserveBudget: false, reasons };
}

export function toggleReserveBudget(draft: WishDraft): WishDraft {
	return draft.reserveBudget
		? { itemIds: [], reserveBudget: false, reasons: {} }
		: { itemIds: [], reserveBudget: true, reasons: {} };
}

export function setWishReason(draft: WishDraft, itemId: string, reason?: WishReason): WishDraft {
	if (!draft.itemIds.includes(itemId)) return draft;
	const reasons = { ...draft.reasons };
	if (reason === undefined) delete reasons[itemId];
	else reasons[itemId] = reason;
	return { ...draft, reasons };
}

export function commonWishItemIds(
	first: Pick<RevealedWishList, 'itemIds'>,
	second: Pick<RevealedWishList, 'itemIds'>
): readonly string[] {
	const firstIds = new Set(first.itemIds);
	return second.itemIds.filter((itemId) => firstIds.has(itemId));
}
