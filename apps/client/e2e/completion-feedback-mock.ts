import { type Page, type Route } from '@playwright/test';
import { type MockApi } from '@duovita/api-client/testing';

/**
 * Feature #54 Playwright overlay for the private completion feedback endpoint.
 *
 * The shared `MockApi` (packages/api-client/testing) is outside this slice's write scope and
 * does not own the 005 feedback route, so this overlay registers the route AFTER
 * `installMockApi` — Playwright matches the latest route first and `route.fallback()` chains
 * everything else back to the contract mock.
 *
 * Semantics mirror the server (WorldService.SubmitChapterFeedbackAsync): only PUT exists, the
 * choice set is enforced, the first answer answers `recorded`, a different later choice
 * supersedes atomically and answers `changed`, and the ack echoes ONLY the caller's own state.
 * There is deliberately no GET: no test may be able to read anyone's answers.
 */

export const APPROVED_CHOICES = ['another_chapter', 'not_now', 'skip'] as const;
export type ApprovedChoice = (typeof APPROVED_CHOICES)[number];

const PROBLEM = (status: number, title: string, detail: string): Record<string, unknown> => ({
	title,
	status,
	detail,
	traceId: null,
	errors: null
});

export class CompletionFeedbackState {
	/** Simulates the retention window closing for the chapter (server 409). */
	retentionClosed = false;
	/** Simulates terminal contact prevention for the caller (server 403). */
	contactPrevented = false;
	/** Every request that reached the feedback endpoint (method + user + body), for wire assertions. */
	readonly requests: Array<{ method: string; user: string | null; body: Record<string, unknown> }> = [];
	/** Latest stored answer per user — mirrors the server's one-active-answer rule. */
	readonly answers = new Map<string, ApprovedChoice>();

	userFromCookie(cookie: string | undefined): string | null {
		return /(?:^|; )duovita\.auth=(alice|bob)(?:;|$)/.exec(cookie ?? '')?.[1] ?? null;
	}

	putFeedback(user: string | null, body: Record<string, unknown>): { status: number; body: unknown } {
		const choice = typeof body.choice === 'string' ? body.choice.trim().toLowerCase() : null;
		if (!choice || !APPROVED_CHOICES.includes(choice as ApprovedChoice)) {
			return { status: 400, body: PROBLEM(400, 'Bad Request', 'Unknown feedback choice.') };
		}
		if (this.retentionClosed) {
			return { status: 409, body: PROBLEM(409, 'Conflict', 'Feedback retention has closed for this chapter.') };
		}
		if (this.contactPrevented) {
			return { status: 403, body: PROBLEM(403, 'Forbidden', 'Contact is prevented for this chapter.') };
		}
		// The server never persists "skip" — mirroring that keeps the overlay honest even though
		// the product UI never sends it.
		if (choice === 'skip') {
			return {
				status: 200,
				body: { chapterId: 'first-home-alice-bob', choice, state: 'skipped', submittedAtUtc: null }
			};
		}
		const previous = this.answers.get(user ?? '');
		this.answers.set(user ?? '', choice as ApprovedChoice);
		return {
			status: 200,
			body: {
				chapterId: 'first-home-alice-bob',
				choice,
				state: previous && previous !== choice ? 'changed' : 'recorded',
				submittedAtUtc: '2026-01-02T10:00:00Z'
			}
		};
	}
}

function postBody(route: Route): Record<string, unknown> {
	try {
		return (route.request().postDataJSON() ?? {}) as Record<string, unknown>;
	} catch {
		return {};
	}
}

/**
 * Registers the Feature #54 feedback route on top of an already-installed `installMockApi`
 * page. Non-PUT feedback requests are recorded and then chained to the contract mock, so a
 * future regression that tried to READ answers would show up both in `state.requests` and as
 * a 404 from the mock.
 */
export async function installCompletionFeedbackOverlay(
	page: Page,
	state: CompletionFeedbackState = new CompletionFeedbackState(),
	api: MockApi
): Promise<CompletionFeedbackState> {
	await page.route('**/api/chapters/*/feedback', async (route) => {
		const request = route.request();
		const user = state.userFromCookie(request.headers()['cookie']);
		state.requests.push({ method: request.method(), user, body: postBody(route) });
		if (request.method() !== 'PUT') {
			await route.fallback();
			return;
		}
		const reply = state.putFeedback(user, postBody(route));
		await route.fulfill({
			status: reply.status,
			contentType: 'application/json',
			body: JSON.stringify(reply.body)
		});
	});

	// Silence the unused-parameter lint: the api handle stays available for future overlays.
	void api;
	return state;
}
