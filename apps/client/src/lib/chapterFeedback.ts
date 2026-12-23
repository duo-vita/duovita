import { isApiError } from '@duovita/api-client';

/**
 * Feature #54 (FR-301/302): the approved feedback choice set. These are the raw, language-
 * independent enum values stored by the server; all participant-visible wording is resolved
 * through i18n at display time. "Skip" never reaches the wire from the UI — it is a local
 * decision that leaves no answer — but the value matches the server enum so a server echo of
 * `skip` (e.g. a race with retention close) still renders neutrally.
 */
export const CHAPTER_FEEDBACK_CHOICES = {
	anotherChapter: 'another_chapter',
	notNow: 'not_now',
	skip: 'skip'
} as const;

export type ChapterFeedbackChoice =
	(typeof CHAPTER_FEEDBACK_CHOICES)[keyof typeof CHAPTER_FEEDBACK_CHOICES];

/** Server ack states for PUT /api/chapters/{id}/feedback (ChapterFeedbackAckStates). */
export const CHAPTER_FEEDBACK_ACK_STATES = {
	recorded: 'recorded',
	changed: 'changed',
	skipped: 'skipped'
} as const;

export type ChapterFeedbackAckState =
	(typeof CHAPTER_FEEDBACK_ACK_STATES)[keyof typeof CHAPTER_FEEDBACK_ACK_STATES];

/**
 * Maps a failed feedback submission to a stable, app-owned i18n key. The three rejection
 * shapes are deliberately indistinguishable to the participant in tone: retention closed
 * (409), contact prevention (403/404) and invalid payloads or network trouble (400/other)
 * all render as one neutral localized line each — never the raw problem detail, never a
 * suggestion that declining was wrong.
 */
export function chapterFeedbackErrorKey(error: unknown): string {
	if (isApiError(error)) {
		if (error.status === 409) return 'chapter.complete.feedbackClosed';
		if (error.status === 403 || error.status === 404) return 'chapter.complete.feedbackUnavailable';
	}
	return 'chapter.complete.feedbackError';
}

/** True when the closed/unavailable rejections must retire the whole control (FR-301). */
export function chapterFeedbackClosed(error: unknown): boolean {
	if (!isApiError(error)) return false;
	return error.status === 409 || error.status === 403 || error.status === 404;
}
