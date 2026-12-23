import type { ChapterMessageView } from '@duovita/api-client';

/**
 * Feature #52 client-side model helpers for chapter communication.
 * The server stays authoritative for ordering, filtering and limits (constitution §II):
 * these helpers only merge and shape server data for rendering.
 */

/** Approved neutral report reason codes (FR-108); labels are localized, ids are language-independent. */
export const REPORT_REASON_IDS = [
	'harassment',
	'sexual-content',
	'violence-threat',
	'doxxing',
	'spam',
	'other'
] as const;

export type ChapterReportReason = (typeof REPORT_REASON_IDS)[number];

/** Contract limit for one chapter message body (FR-102). */
export const MAX_MESSAGE_LENGTH = 600;

/** Defensive client page bound; the server clamps `take` per page as well. */
export const MAX_MESSAGE_HISTORY_PAGES = 20;

/** Page size requested per GET /messages call. */
export const MESSAGE_PAGE_SIZE = 50;

export interface ChapterMessagesCache {
	readonly messages: readonly ChapterMessageView[];
	readonly latestSeq: number;
	/** False when the history bound above stopped the reconstruction early. */
	readonly complete: boolean;
}

/** Sorts by the authoritative sequence and removes duplicate message ids (merge of pages/retries). */
export function orderAndDedupeMessages(
	messages: readonly ChapterMessageView[]
): ChapterMessageView[] {
	const seen = new Set<string>();
	const unique = messages.filter((message) => {
		if (seen.has(message.messageId)) return false;
		seen.add(message.messageId);
		return true;
	});
	return unique.sort((left, right) => left.seq - right.seq);
}

/**
 * Merges one authoritative page (or one sent message) into the cache. A message the server
 * already returned (replayed send) does not produce a duplicate.
 */
export function mergeChapterMessages(
	current: ChapterMessagesCache | undefined,
	incoming: readonly ChapterMessageView[],
	latestSeq: number,
	complete = current?.complete ?? false
): ChapterMessagesCache {
	const merged = orderAndDedupeMessages([...(current?.messages ?? []), ...incoming]);
	return { messages: merged, latestSeq: Math.max(current?.latestSeq ?? 0, latestSeq), complete };
}

/** Client-side send gate mirroring the contract: non-empty, within the approved limit. */
export function canSendChapterMessage(body: string): boolean {
	const trimmed = body.trim();
	return trimmed.length > 0 && trimmed.length <= MAX_MESSAGE_LENGTH;
}

/** Neutral error key for a send/report failure, mapped from the HTTP status. */
export function communicationErrorKind(error: unknown): 'validation' | 'rate-limited' | 'unavailable' | 'generic' {
	const status = typeof error === 'object' && error !== null && 'status' in error
		? Number((error as { status?: unknown }).status)
		: NaN;
	if (status === 400 || status === 413) return 'validation';
	if (status === 409) return 'rate-limited';
	if (status === 403) return 'unavailable';
	return 'generic';
}

/** Formats an authoritative UTC timestamp for the current locale; never guessed, server-owned value. */
export function formatMessageTimestamp(createdAtUtc: string, locale: 'ru' | 'en'): string {
	const date = new Date(createdAtUtc);
	if (Number.isNaN(date.getTime())) return '';
	return new Intl.DateTimeFormat(locale === 'ru' ? 'ru-RU' : 'en-US', {
		dateStyle: 'short',
		timeStyle: 'short'
	}).format(date);
}
