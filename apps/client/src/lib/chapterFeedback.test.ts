import { describe, expect, it } from 'vitest';
import { ApiError } from '@duovita/api-client';
import { chapterFeedbackClosed, chapterFeedbackErrorKey } from './chapterFeedback';

describe('chapterFeedbackErrorKey', () => {
	it('maps the retention-close conflict to the neutral closed line', () => {
		expect(chapterFeedbackErrorKey(new ApiError(409, { title: 'Conflict', status: 409, detail: 'Retention closed.' }))).toBe('chapter.complete.feedbackClosed');
		expect(chapterFeedbackClosed(new ApiError(409, null))).toBe(true);
	});

	it('maps contact prevention to the neutral unavailable line', () => {
		expect(chapterFeedbackErrorKey(new ApiError(403, { title: 'Forbidden', status: 403, detail: 'Contact prevented.' }))).toBe('chapter.complete.feedbackUnavailable');
		expect(chapterFeedbackErrorKey(new ApiError(404, { title: 'Not Found', status: 404, detail: 'Chapter not found.' }))).toBe('chapter.complete.feedbackUnavailable');
		expect(chapterFeedbackClosed(new ApiError(403, null))).toBe(true);
	});

	it('maps invalid payloads, auth loss and network trouble to the retryable neutral line', () => {
		expect(chapterFeedbackErrorKey(new ApiError(400, { title: 'Bad Request', status: 400, detail: 'Unknown feedback choice.' }))).toBe('chapter.complete.feedbackError');
		expect(chapterFeedbackErrorKey(new ApiError(401, null))).toBe('chapter.complete.feedbackError');
		expect(chapterFeedbackErrorKey(new Error('fetch failed'))).toBe('chapter.complete.feedbackError');
		expect(chapterFeedbackClosed(new Error('fetch failed'))).toBe(false);
	});
});
