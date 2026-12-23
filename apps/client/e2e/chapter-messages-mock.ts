import { type Page, type Route } from '@playwright/test';
import { headersToRecord, type MockApi, type MockRequest } from '@duovita/api-client/testing';

/**
 * Feature #52 Playwright overlay for the chapter communication endpoints.
 *
 * The shared `MockApi` (packages/api-client/testing) does not own the 003 message/report/block
 * routes and is outside this slice's write scope, so this overlay registers Playwright routes
 * AFTER `installMockApi` — Playwright matches the latest route first, and `route.fallback()`
 * chains everything else back to the contract mock.
 *
 * Semantics mirror the server contract: messages page forward by `afterSeq` in ascending seq,
 * empty/over-600/filtered bodies are rejected with a problem 400, reports are rate-limited with
 * 409, and a successful block applies terminal contact prevention: the chapter read, message
 * read and message send all become 403 for BOTH participants (no state details revealed).
 */

export const CHAPTER_ID = 'first-home-alice-bob';

const PROBLEM = (status: number, title: string, detail: string): Record<string, unknown> => ({
	title,
	status,
	detail,
	traceId: null,
	errors: null
});

const REASON_CODES = new Set(['harassment', 'sexual-content', 'violence-threat', 'doxxing', 'spam', 'other']);

/** The deterministic disallowed-content class used by tests; logged pattern id only. */
const FILTER_PATTERN_ID = 'pattern-spam-links';
const FILTERED_FRAGMENT = 'http://spam.example';

export interface StubChapterMessage {
	messageId: string;
	chapterId: string;
	seq: number;
	senderUserName: string;
	senderParticipantId: string;
	body: string;
	createdAtUtc: string;
}

export class ChapterCommunicationState {
	readonly messages: StubChapterMessage[] = [];
	blocked = false;
	rateLimitReports = false;
	private seq = 0;
	private reportSeq = 0;

	participantIdFor(userName: string): string {
		return userName === 'alice' ? 'participant-alice' : 'participant-bob';
	}

	send(userName: string, body: string): { status: number; body: unknown } {
		if (this.blocked) return { status: 403, body: PROBLEM(403, 'Forbidden', 'Chapter communication is not available.') };
		if (!body.trim()) return { status: 400, body: PROBLEM(400, 'Bad Request', 'A message must contain text.') };
		if (body.length > 600) return { status: 400, body: PROBLEM(400, 'Bad Request', 'A message must be at most 600 characters.') };
		if (body.includes(FILTERED_FRAGMENT)) {
			return {
				status: 400,
				body: PROBLEM(400, 'Bad Request', `The message was not sent: content is not allowed here (${FILTER_PATTERN_ID}).`)
			};
		}
		this.seq += 1;
		const message: StubChapterMessage = {
			messageId: `00000000-0000-4000-8000-${String(this.seq).padStart(12, '0')}`,
			chapterId: CHAPTER_ID,
			seq: this.seq,
			senderUserName: userName,
			senderParticipantId: this.participantIdFor(userName),
			body,
			createdAtUtc: '2026-01-01T10:00:00Z'
		};
		this.messages.push(message);
		return { status: 201, body: message };
	}

	list(afterSeq: number, take: number): { status: number; body: unknown } {
		if (this.blocked) return { status: 403, body: PROBLEM(403, 'Forbidden', 'Chapter communication is not available.') };
		const page = this.messages.filter((message) => message.seq > afterSeq).slice(0, Math.max(1, Math.min(take, 100)));
		return { status: 200, body: { chapterId: CHAPTER_ID, latestSeq: this.messages.length, messages: page } };
	}

	fileReport(reasonCode: string): { status: number; body: unknown } {
		if (this.blocked) return { status: 403, body: PROBLEM(403, 'Forbidden', 'Chapter communication is not available.') };
		if (this.rateLimitReports) return { status: 409, body: PROBLEM(409, 'Conflict', 'Too many reports in a short time.') };
		if (!REASON_CODES.has(reasonCode)) return { status: 400, body: PROBLEM(400, 'Bad Request', 'An approved reason code is required.') };
		this.reportSeq += 1;
		return {
			status: 201,
			body: {
				reportId: `30000000-0000-4000-8000-${String(this.reportSeq).padStart(12, '0')}`,
				status: 'submitted',
				createdAtUtc: '2026-01-01T10:05:00Z'
			}
		};
	}

	block(): { status: number; body: unknown } {
		this.blocked = true;
		return { status: 200, body: { version: 99 } };
	}
}

function postBody(route: Route): Record<string, unknown> {
	try {
		return (route.request().postDataJSON() ?? {}) as Record<string, unknown>;
	} catch {
		return {};
	}
}

async function fulfill(route: Route, reply: { status: number; body: unknown }): Promise<void> {
	await route.fulfill({
		status: reply.status,
		contentType: 'application/json',
		body: JSON.stringify(reply.body)
	});
}

/**
 * Registers the Feature #52 routes on top of an already-installed `installMockApi` page.
 * The chapter GET is delegated to the contract mock and then patched: the shared mock predates
 * Feature #52 and does not advertise the `block` valid action, so this overlay adds it without
 * touching the contract package. When terminal contact prevention applies, the chapter read is
 * 403 for BOTH participants, mirroring the real read model. Returns the shared state so a test
 * can drive block/rate-limit switches deterministically.
 */
export async function installChapterCommunicationOverlay(
	page: Page,
	state: ChapterCommunicationState = new ChapterCommunicationState(),
	api: MockApi
): Promise<ChapterCommunicationState> {
	const chapterPattern = `**/api/chapters/${CHAPTER_ID}`;

	await page.route(chapterPattern, async (route) => {
		if (route.request().method() !== 'GET') {
			await route.fallback();
			return;
		}
		if (state.blocked) {
			await fulfill(route, { status: 403, body: PROBLEM(403, 'Forbidden', 'Chapter contact is no longer available.') });
			return;
		}
		const request = route.request();
		const mockRequest: MockRequest = {
			method: request.method(),
			url: request.url(),
			headers: headersToRecord(request.headers()),
			body: undefined
		};
		const response = await api.handle(mockRequest);
		if (response.status !== 200 || !response.body || typeof response.body !== 'object') {
			await fulfill(route, { status: response.status, body: response.body });
			return;
		}
		const view = response.body as { self?: { validActions?: string[] } };
		// The contract nests the caller's valid actions under `self` (ChapterActorView).
		if (Array.isArray(view.self?.validActions) && !view.self.validActions.includes('block')) {
			view.self.validActions.push('block');
		}
		await fulfill(route, { status: response.status, body: view });
	});

	await page.route(`${chapterPattern}/messages*`, async (route) => {
		const request = route.request();
		const user = /(?:^|; )duovita\.auth=(alice|bob)(?:;|$)/.exec(request.headers()['cookie'] ?? '')?.[1];
		if (!user) {
			await fulfill(route, { status: 401, body: PROBLEM(401, 'Unauthorized', 'Sign in first.') });
			return;
		}
		if (request.method() === 'POST') {
			await fulfill(route, state.send(user, String(postBody(route).body ?? '')));
			return;
		}
		const url = new URL(request.url());
		await fulfill(route, state.list(Number(url.searchParams.get('afterSeq') ?? 0), Number(url.searchParams.get('take') ?? 100)));
	});

	await page.route(`${chapterPattern}/reports`, async (route) => {
		await fulfill(route, state.fileReport(String(postBody(route).reasonCode ?? '')));
	});

	await page.route(`${chapterPattern}/block`, async (route) => {
		await fulfill(route, state.block());
	});

	return state;
}
