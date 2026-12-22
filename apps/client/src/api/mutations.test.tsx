import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { act, renderHook } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { useSubmitChapterWishes } from './mutations';

function wrapper(queryClient: QueryClient) {
	return function Wrapper({ children }: { children: ReactNode }) {
		return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
	};
}

describe('chapter mutation idempotency', () => {
	let mock: MockApi;
	let uninstall: () => void;

	beforeEach(() => {
		const installed = installFetchMock();
		mock = installed.mock;
		uninstall = installed.uninstall;
		mock.loginAs('alice');
	});
	afterEach(() => uninstall());

	it('reuses one immutable key when the same command instance is retried after an unknown result', async () => {
		const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
		const { result } = renderHook(() => useSubmitChapterWishes('first-home-alice-bob'), { wrapper: wrapper(queryClient) });
		const input = {
			selectionIds: ['table-kitchen'],
			reserveBudget: false,
			reasons: { 'table-kitchen': 'practical' },
			expectedVersion: 1,
			draftVersion: 1
		};
		mock.unknownNextChapterResult = true;

		await act(async () => {
			await expect(result.current.mutateAsync(input)).rejects.toMatchObject({ status: 503 });
		});
		await act(async () => {
			await expect(result.current.mutateAsync(input)).resolves.toMatchObject({ version: 2 });
		});

		const requests = mock.calls.filter((call) => call.method === 'PUT' && call.url.endsWith('/api/chapters/first-home-alice-bob/wishes'));
		expect(requests).toHaveLength(2);
		expect(requests[0].headers['idempotency-key']).toBeTruthy();
		expect(requests[1].headers['idempotency-key']).toBe(requests[0].headers['idempotency-key']);
		expect(mock.chapter.view('alice')?.self.wish?.selectionIds).toEqual(['table-kitchen']);
	});
});
