import type { MockApi } from '@duovita/api-client/testing';
import type { ProgressView, ReminderItemView, ReminderSettingsView } from '@duovita/api-client';

/**
 * Test-only stand-in for the three Feature #53 endpoints that the shared
 * packages/api-client mock does not own (it is outside the frontend slice's write scope).
 * Shapes mirror the generated contract and the server endpoints (404 progress for no live
 * pair, Validation problem 400 for invalid zone / quiet hours).
 */
export class ProgressionStub {
	progress: ProgressView | null = {
		pairKey: 'pair-alice-bob',
		sequenceId: 'curated-v1',
		sequenceVersion: 1,
		state: 'awaitingNext',
		messageKey: 'progression.awaitingNextChapter',
		currentChapterId: 'first-home-alice-bob',
		completedChapterId: 'first-home-alice-bob',
		nextScenarioDefinitionId: 'second-home',
		nextPosition: 1,
		lastTransitionAtUtc: '2026-01-02T09:00:00Z'
	};
	settings: ReminderSettingsView = {
		optIn: false,
		ianaTimeZone: null,
		quietStart: null,
		quietEnd: null,
		capPerPendingItem: 1
	};
	items: ReminderItemView[] = [];
	/** Forces the next PUT to fail with the server's Validation problem. */
	forceSaveValidation = false;
	readonly puts: Array<{ body: Record<string, unknown>; headers: Record<string, string> }> = [];

	handle(url: string, method: string, body: unknown, headers: Record<string, string>): Response | null {
		const path = new URL(url, 'http://duovita.test').pathname;

		if (path === '/api/progress' && method === 'GET') {
			if (!this.progress) return this.problem(404, 'Not Found', 'No live pair chapter was found for this session.');
			return this.json(this.progress);
		}

		if (path === '/api/reminders/settings') {
			if (method === 'GET') return this.json(this.settings);
			if (method === 'PUT') {
				this.puts.push({
					body: (body ?? {}) as Record<string, unknown>,
					headers
				});
				const request = (body ?? {}) as { optIn?: boolean; ianaTimeZone?: string | null; quietStart?: string | null; quietEnd?: string | null };
				if (this.forceSaveValidation) {
					this.forceSaveValidation = false;
					return this.problem(400, 'Bad Request', 'Opting in requires a valid IANA time zone.');
				}
				if (request.optIn && !request.ianaTimeZone) {
					return this.problem(400, 'Bad Request', 'Opting in requires a valid IANA time zone.');
				}
				const quietStartText = typeof request.quietStart === 'string' ? request.quietStart : null;
				const quietEndText = typeof request.quietEnd === 'string' ? request.quietEnd : null;
				if ((quietStartText === null) !== (quietEndText === null)) {
					return this.problem(400, 'Bad Request', 'Quiet hours require both start and end.');
				}
				if (
					(quietStartText !== null && !/^([01]\d|2[0-3]):[0-5]\d$/.test(quietStartText)) ||
					(quietEndText !== null && !/^([01]\d|2[0-3]):[0-5]\d$/.test(quietEndText))
				) {
					return this.problem(400, 'Bad Request', 'Quiet hours must use the HH:mm format.');
				}
				this.settings = {
					optIn: request.optIn === true,
					ianaTimeZone: request.ianaTimeZone ?? null,
					quietStart: request.quietStart ?? null,
					quietEnd: request.quietEnd ?? null,
					capPerPendingItem: this.settings.capPerPendingItem
				};
				return this.json(this.settings);
			}
		}

		if (path === '/api/reminders' && method === 'GET') {
			return this.json(this.items);
		}

		return null;
	}

	private json(payload: unknown): Response {
		return new Response(JSON.stringify(payload), { status: 200 });
	}

	private problem(status: number, title: string, detail: string): Response {
		return new Response(JSON.stringify({ title, status, detail, traceId: null, errors: null }), { status });
	}
}

/** Wraps installFetchMock so the stub answers first and the contract mock handles the rest. */
export function installProgressionStub(mock: MockApi, stub: ProgressionStub): () => void {
	mock.loginAs('alice');
	const contractFetch = globalThis.fetch;
	globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
		const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
		const stubbed = stub.handle(
			url,
			init?.method ?? 'GET',
			typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
			new Headers(init?.headers) as unknown as Record<string, string>
		);
		if (stubbed) return stubbed;
		return contractFetch(input, init);
	};
	return () => {
		globalThis.fetch = contractFetch;
	};
}
