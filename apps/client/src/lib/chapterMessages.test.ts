import { describe, expect, it } from 'vitest';
import type { ChapterMessageView } from '@duovita/api-client';
import {
	canSendChapterMessage,
	communicationErrorKind,
	formatMessageTimestamp,
	MAX_MESSAGE_LENGTH,
	mergeChapterMessages,
	orderAndDedupeMessages,
	REPORT_REASON_IDS
} from './chapterMessages';

function message(seq: number, messageId = `m${seq}`, body = `body ${seq}`): ChapterMessageView {
	return {
		messageId,
		chapterId: 'first-home-alice-bob',
		seq,
		senderUserName: 'alice',
		senderParticipantId: 'participant-alice',
		body,
		createdAtUtc: '2026-01-01T10:00:00Z'
	};
}

describe('orderAndDedupeMessages', () => {
	it('sorts by the authoritative sequence regardless of arrival order', () => {
		const ordered = orderAndDedupeMessages([message(3), message(1), message(2)]);
		expect(ordered.map((entry) => entry.seq)).toEqual([1, 2, 3]);
	});

	it('removes duplicates by message id and keeps one entry per seq', () => {
		const merged = orderAndDedupeMessages([message(1), message(1, 'm1'), message(2, 'm2')]);
		expect(merged).toHaveLength(2);
		expect(merged.map((entry) => entry.messageId)).toEqual(['m1', 'm2']);
	});

	it('returns an empty array for empty input', () => {
		expect(orderAndDedupeMessages([])).toEqual([]);
	});
});

describe('mergeChapterMessages', () => {
	it('creates an initial cache from a page of messages', () => {
		const cache = mergeChapterMessages(undefined, [message(1), message(2)], 2);
		expect(cache.messages).toHaveLength(2);
		expect(cache.latestSeq).toBe(2);
		expect(cache.complete).toBe(false);
	});

	it('merges a sent message without duplicating a replayed send', () => {
		const current = { messages: [message(1)], latestSeq: 1, complete: true };
		const next = mergeChapterMessages(current, [message(2, 'm2')], 2);
		expect(next.messages.map((entry) => entry.seq)).toEqual([1, 2]);
		const replayed = mergeChapterMessages(next, [message(2, 'm2')], 2);
		expect(replayed.messages).toHaveLength(2);
		expect(replayed.latestSeq).toBe(2);
	});
});

describe('canSendChapterMessage', () => {
	it('rejects empty and whitespace-only bodies', () => {
		expect(canSendChapterMessage('')).toBe(false);
		expect(canSendChapterMessage('   \n\t ')).toBe(false);
	});

	it('rejects bodies over the approved 600-character limit', () => {
		expect(canSendChapterMessage('a'.repeat(MAX_MESSAGE_LENGTH))).toBe(true);
		expect(canSendChapterMessage('a'.repeat(MAX_MESSAGE_LENGTH + 1))).toBe(false);
	});

	it('accepts an ordinary trimmed message', () => {
		expect(canSendChapterMessage('  привет  ')).toBe(true);
	});
});

describe('communicationErrorKind', () => {
	it('maps contract statuses to neutral UI states', () => {
		expect(communicationErrorKind({ status: 400 })).toBe('validation');
		expect(communicationErrorKind({ status: 413 })).toBe('validation');
		expect(communicationErrorKind({ status: 409 })).toBe('rate-limited');
		expect(communicationErrorKind({ status: 403 })).toBe('unavailable');
		expect(communicationErrorKind({ status: 500 })).toBe('generic');
		expect(communicationErrorKind(new Error('network'))).toBe('generic');
	});
});

describe('REPORT_REASON_IDS', () => {
	it('matches the approved neutral reason codes exactly', () => {
		expect([...REPORT_REASON_IDS]).toEqual([
			'harassment',
			'sexual-content',
			'violence-threat',
			'doxxing',
			'spam',
			'other'
		]);
	});
});

describe('formatMessageTimestamp', () => {
	it('formats an authoritative timestamp for both locales and never invents one', () => {
		expect(formatMessageTimestamp('2026-01-01T10:00:00Z', 'en')).not.toBe('');
		expect(formatMessageTimestamp('2026-01-01T10:00:00Z', 'ru')).not.toBe('');
		expect(formatMessageTimestamp('not-a-date', 'en')).toBe('');
	});
});
