import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { ProgressionPanel } from './ProgressionPanel';
import { installProgressionStub, ProgressionStub } from '../../test/progressionStub';
import { initI18n } from '../../i18n';

async function renderPanel(locale: 'ru' | 'en'): Promise<QueryClient> {
	await initI18n(locale);
	const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
	render(
		<QueryClientProvider client={queryClient}>
			<MemoryRouter>
				<ProgressionPanel />
			</MemoryRouter>
		</QueryClientProvider>
	);
	return queryClient;
}

describe('ProgressionPanel (T011)', () => {
	let mock: MockApi;
	let stub: ProgressionStub;
	let restore: () => void;
	let uninstall: () => void;

	beforeEach(() => {
		const installed = installFetchMock();
		mock = installed.mock;
		uninstall = installed.uninstall;
		stub = new ProgressionStub();
		restore = installProgressionStub(mock, stub);
	});
	afterEach(() => {
		restore();
		uninstall();
	});

	it('renders the authoritative next step in Russian without urgency or countdown', async () => {
		await renderPanel('ru');
		await waitFor(() =>
			expect(screen.getByText('Прогресс истории')).toBeDefined()
		);
		expect(
			screen.getByText(
				'Следующая глава вашей общей истории готова к началу. Возвращайтесь, когда захотите.'
			)
		).toBeDefined();
		expect(screen.queryByRole('link')).toBeNull();
		expect(screen.queryByText(/секунд|осталось|дедлайн|countdown/i)).toBeNull();
	});

	it('links back to the current chapter while it is still in progress', async () => {
		stub.progress = {
			pairKey: 'pair-alice-bob',
			sequenceId: 'curated-v1',
			sequenceVersion: 1,
			state: 'inProgress',
			messageKey: 'progression.awaitingNextChapter',
			currentChapterId: 'first-home-alice-bob',
			completedChapterId: null,
			nextScenarioDefinitionId: null,
			nextPosition: null,
			lastTransitionAtUtc: null
		};
		await renderPanel('ru');
		await waitFor(() => expect(screen.getByText('Прогресс истории')).toBeDefined());
		expect(screen.getByRole('link', { name: 'Продолжить главу' }).getAttribute('href')).toBe(
			'/chapters/first-home-alice-bob'
		);
	});

	it('renders the same authoritative state in English', async () => {
		await renderPanel('en');
		await waitFor(() => expect(screen.getByText('Story progress')).toBeDefined());
		expect(
			screen.getByText(
				'The next chapter of your shared story is ready to begin. Return whenever you like.'
			)
		).toBeDefined();
	});

	it('renders the neutral sequence-complete state instead of inventing a scenario', async () => {
		stub.progress = {
			pairKey: 'pair-alice-bob',
			sequenceId: 'curated-v1',
			sequenceVersion: 1,
			state: 'sequenceComplete',
			messageKey: 'progression.sequenceComplete',
			currentChapterId: null,
			completedChapterId: 'first-home-alice-bob',
			nextScenarioDefinitionId: null,
			nextPosition: null,
			lastTransitionAtUtc: '2026-01-02T09:00:00Z'
		};
		await renderPanel('ru');
		await waitFor(() =>
			expect(
				screen.getByText('Запланированная последовательность глав завершена. Спасибо, что прошли её вместе.')
			).toBeDefined()
		);
		expect(screen.queryByRole('link')).toBeNull();
	});

	it('renders the neutral paused state', async () => {
		stub.progress = {
			pairKey: 'pair-alice-bob',
			sequenceId: 'curated-v1',
			sequenceVersion: 1,
			state: 'paused',
			messageKey: 'progression.paused',
			currentChapterId: 'first-home-alice-bob',
			completedChapterId: null,
			nextScenarioDefinitionId: null,
			nextPosition: null,
			lastTransitionAtUtc: null
		};
		await renderPanel('ru');
		await waitFor(() =>
			expect(screen.getByText('История на паузе. Пока вы оба не вернётесь, ничего не меняется.')).toBeDefined()
		);
	});

	it('stays silent when the caller has no live pair (404) or the pair ended', async () => {
		stub.progress = null;
		const queryClient = await renderPanel('ru');
		await waitFor(() => expect(queryClient.getQueryState(['progress'])?.status).toBe('success'));
		expect(screen.queryByTestId('progression-panel')).toBeNull();

		stub.progress = {
			pairKey: 'pair-alice-bob',
			sequenceId: 'curated-v1',
			sequenceVersion: 1,
			state: 'ended',
			messageKey: 'progression.awaitingNextChapter',
			currentChapterId: 'first-home-alice-bob',
			completedChapterId: null,
			nextScenarioDefinitionId: null,
			nextPosition: null,
			lastTransitionAtUtc: null
		};
		await queryClient.refetchQueries({ queryKey: ['progress'] });
		await waitFor(() => expect(queryClient.getQueryState(['progress'])?.data).not.toBeNull());
		expect(screen.queryByTestId('progression-panel')).toBeNull();
	});
});
