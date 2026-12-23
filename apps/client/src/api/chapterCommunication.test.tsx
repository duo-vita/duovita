import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { act, renderHook, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { installFetchMock, MockApi } from '@duovita/api-client/testing';
import { useBlockChapter, useFileChapterReport, useSendChapterMessage } from './mutations';
import { useChapterMessages, queryKeys } from './queries';

const CHAPTER_ID = 'first-home-alice-bob';

interface MockReply {
	status: number;
	body?: unknown;
	headers?: Record<string, string>;
}

/**
 * Contract-faithful stand-in for the three Feature #52 endpoints that the shared
 * packages/api-client mock does not own (it is outside this slice's write scope).
 * Message semantics mirror the server: seq > afterSeq, ascending, validation and rate limits.
 */
class CommunicationStub {
	readonly messages: Array<{ messageId: string; seq: number; senderUserName: string; body: string; createdAtUtc: string }> = [];
	blocked = false;
	rateLimitReports = false;
	/** Simulated unknown network results (503) that never persist anything. */
	forceSendFailures = 0;
	sentIdempotencyKeys: string[] = [];

	handle(url: string, method: string, body: unknown, headers: Record<string, string>): MockReply | null {
		const path = new URL(url, 'http://duovita.test');
		const messagesMatch = path.pathname.match(/^\/api\/chapters\/([^/]+)\/messages$/);
		if (messagesMatch) {
			if (this.blocked) return { status: 403, body: { title: 'Forbidden', status: 403, detail: 'Chapter communication is not available.' } };
			if (method === 'POST') {
				this.sentIdempotencyKeys.push(headers['idempotency-key'] ?? '');
				if (this.forceSendFailures > 0) {
					this.forceSendFailures -= 1;
					return { status: 503, body: { title: 'Service Unavailable', status: 503, detail: 'The result is unknown; refetch the authoritative state.' } };
				}
				const text = typeof (body as { body?: unknown })?.body === 'string' ? (body as { body: string }).body : '';
				if (!text.trim()) return { status: 400, body: { title: 'Bad Request', status: 400, detail: 'A message must contain text.' } };
				if (text.length > 600) return { status: 400, body: { title: 'Bad Request', status: 400, detail: 'A message must be at most 600 characters.' } };
				const seq = this.messages.length + 1;
				const created = {
					messageId: `stub-message-${seq}`,
					chapterId: CHAPTER_ID,
					seq,
					senderUserName: 'alice',
					senderParticipantId: 'participant-alice',
					body: text,
					createdAtUtc: '2026-01-01T10:00:00Z'
				};
				this.messages.push(created);
				return { status: 201, body: created };
			}
			if (method === 'GET') {
				const afterSeq = Number(path.searchParams.get('afterSeq') ?? 0);
				const take = Number(path.searchParams.get('take') ?? 100);
				const page = this.messages.filter((message) => message.seq > afterSeq).slice(0, take);
				return {
					status: 200,
					body: { chapterId: CHAPTER_ID, latestSeq: this.messages.length, messages: page }
				};
			}
			return null;
		}

		if (path.pathname === `/api/chapters/${CHAPTER_ID}/reports` && method === 'POST') {
			if (this.rateLimitReports) return { status: 409, body: { title: 'Conflict', status: 409, detail: 'Too many reports.' } };
			const reasonCode = (body as { reasonCode?: unknown })?.reasonCode;
			if (typeof reasonCode !== 'string' || reasonCode.length === 0) {
				return { status: 400, body: { title: 'Bad Request', status: 400, detail: 'A reason code is required.' } };
			}
			return {
				status: 201,
				body: { reportId: 'stub-report-1', status: 'submitted', createdAtUtc: '2026-01-01T10:05:00Z' }
			};
		}

		if (path.pathname === `/api/chapters/${CHAPTER_ID}/block` && method === 'POST') {
			this.blocked = true;
			return { status: 200, body: { version: 42 } };
		}

		return null;
	}
}

function headersToRecord(headers: HeadersInit | undefined): Record<string, string> {
	const record: Record<string, string> = {};
	new Headers(headers).forEach((value, key) => {
		record[key.toLowerCase()] = value;
	});
	return record;
}

function wrapper(queryClient: QueryClient) {
	return function Wrapper({ children }: { children: ReactNode }) {
		return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
	};
}

describe('chapter communication mutations and history', () => {
	let mock: MockApi;
	let stub: CommunicationStub;
	let uninstall: () => void;

	beforeEach(() => {
		const installed = installFetchMock();
		mock = installed.mock;
		uninstall = installed.uninstall;
		mock.loginAs('alice');
		stub = new CommunicationStub();
		const contractFetch = globalThis.fetch;
		globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
			const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
			const stubbed = stub.handle(
				url,
				init?.method ?? 'GET',
				typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
				headersToRecord(init?.headers)
			);
			if (stubbed) {
				return new Response(stubbed.body === undefined ? null : JSON.stringify(stubbed.body), {
					status: stubbed.status,
					headers: stubbed.headers
				});
			}
			return contractFetch(input, init);
		};
	});

	afterEach(() => uninstall());

	it('sends a message with an idempotency key and reconstructs the ordered history', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const rendered = renderHook(
			() => ({ send: useSendChapterMessage(CHAPTER_ID), history: useChapterMessages(CHAPTER_ID) }),
			{ wrapper: wrapper(queryClient) }
		);

		await act(async () => {
			await expect(rendered.result.current.send.mutateAsync('Привет!')).resolves.toMatchObject({ seq: 1, body: 'Привет!' });
		});

		await waitFor(() => {
			expect(rendered.result.current.history.data?.messages.map((message) => message.seq)).toEqual([1]);
		});
		expect(stub.sentIdempotencyKeys.filter((key) => key.length > 0)).toHaveLength(1);
	});

	it('keeps one idempotency key when the same message is retried after an unknown result', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const { result } = renderHook(() => useSendChapterMessage(CHAPTER_ID), { wrapper: wrapper(queryClient) });

		stub.forceSendFailures = 1;
		let failure: unknown = null;
		await act(async () => {
			failure = await result.current.mutateAsync('второе сообщение').catch((error: unknown) => error);
		});
		expect(failure).toMatchObject({ status: 503 });

		await act(async () => {
			await expect(result.current.mutateAsync('второе сообщение')).resolves.toMatchObject({ seq: 1 });
		});
		expect(stub.messages).toHaveLength(1);
			expect(stub.sentIdempotencyKeys).toHaveLength(2);
			expect(stub.sentIdempotencyKeys[0]).toBe(stub.sentIdempotencyKeys[1]);
		});

		it('sends the identical text twice as two distinct actions with two distinct keys (M5)', async () => {
			const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
			const { result } = renderHook(() => useSendChapterMessage(CHAPTER_ID), { wrapper: wrapper(queryClient) });

			await act(async () => {
				await expect(result.current.mutateAsync('ok')).resolves.toMatchObject({ seq: 1 });
			});
			await act(async () => {
				await expect(result.current.mutateAsync('ok')).resolves.toMatchObject({ seq: 2 });
			});

			// Two deliberate sends of the same text are two messages, never a replay of the first.
			expect(stub.messages.map((message) => message.body)).toEqual(['ok', 'ok']);
			expect(stub.sentIdempotencyKeys).toHaveLength(2);
			expect(stub.sentIdempotencyKeys[0]).not.toBe(stub.sentIdempotencyKeys[1]);
		});

	it('surfaces validation, rate-limit and contact-prevented rejections as statuses', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const { result } = renderHook(() => useSendChapterMessage(CHAPTER_ID), { wrapper: wrapper(queryClient) });

		await act(async () => {
			await expect(result.current.mutateAsync('   ')).rejects.toMatchObject({ status: 400 });
		});
		await act(async () => {
			await expect(result.current.mutateAsync('a'.repeat(601))).rejects.toMatchObject({ status: 400 });
		});
		stub.blocked = true;
		await act(async () => {
			await expect(result.current.mutateAsync('привет')).rejects.toMatchObject({ status: 403 });
		});
		expect(stub.messages).toHaveLength(0);
	});

	it('files a report and surfaces the server rate limit as 409', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const { result } = renderHook(() => useFileChapterReport(CHAPTER_ID), { wrapper: wrapper(queryClient) });

		await act(async () => {
			await expect(
				result.current.mutateAsync({ reasonCode: 'harassment', messageIds: ['stub-message-1'] })
			).resolves.toMatchObject({ status: 'submitted' });
		});

		stub.rateLimitReports = true;
		await act(async () => {
			await expect(result.current.mutateAsync({ reasonCode: 'spam', messageIds: [] })).rejects.toMatchObject({ status: 409 });
		});
	});

	it('blocks contact through the chapter mutation contract', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const { result } = renderHook(() => useBlockChapter(CHAPTER_ID), { wrapper: wrapper(queryClient) });

		await act(async () => {
			await expect(result.current.mutateAsync({ expectedVersion: 1 })).resolves.toMatchObject({ version: 42 });
		});
		expect(stub.blocked).toBe(true);
		expect(queryKeys.chapterMessages(CHAPTER_ID)).toEqual(['chapters', CHAPTER_ID, 'messages']);
	});
});
