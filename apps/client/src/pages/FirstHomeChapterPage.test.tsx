import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { installFetchMock, type ChapterCommand, type MockApi } from '@duovita/api-client/testing';
import { renderWithProviders } from '../test/render';
import { FirstHomeChapterPage } from './FirstHomeChapterPage';

const liveState = vi.hoisted(() => ({ status: 'connected' as 'connected' | 'disconnected' }));

vi.mock('../hooks/useWorldLiveUpdates', () => ({
	useChapterLiveUpdates: () => liveState.status
}));

vi.mock('../components/world/ApartmentGame', () => ({
	ApartmentGame: () => <div aria-label="chapter scene" />
}));

function command(mock: MockApi, actor: string, operation: string): ChapterCommand {
	return {
		actor,
		expectedVersion: mock.chapter.view(actor)?.version ?? 1,
		idempotencyKey: `${actor}-${operation}-${Math.random()}`
	};
}

function revealWishes(mock: MockApi): void {
	mock.chapter.submitWishes({
		...command(mock, 'alice', 'wishes'),
		selectionIds: ['table-kitchen'],
		reserveBudget: false,
		reasons: { 'table-kitchen': 'practical' },
		draftVersion: 1
	});
	mock.chapter.submitWishes({
		...command(mock, 'bob', 'wishes'),
		selectionIds: ['sofa'],
		reserveBudget: false,
		reasons: { sofa: 'comfort' },
		draftVersion: 1
	});
}

function proposeTable(mock: MockApi): string {
	mock.chapter.propose({ ...command(mock, 'alice', 'propose'), itemId: 'table-kitchen', quantity: 1 });
	const proposal = mock.chapter.view('alice')?.proposals.find((entry) => entry.status === 'pending');
	if (!proposal) throw new Error('proposal fixture missing');
	return proposal.proposalId;
}

function advanceVersion(mock: MockApi): void {
	const current = mock.chapter.view('alice')?.version ?? mock.chapter.view('bob')?.version ?? 1;
	Reflect.set(mock.chapter as object, 'version', current + 1);
}

async function renderChapter(mock: MockApi, actor: 'alice' | 'bob' = 'alice') {
	mock.loginAs(actor);
	return renderWithProviders(
		<Routes>
			<Route path="/chapters/:chapterId" element={<FirstHomeChapterPage />} />
		</Routes>,
		{ route: '/chapters/first-home-alice-bob' }
	);
}

describe('FirstHomeChapterPage', () => {
	let mock: MockApi;
	let uninstall: () => void;

	beforeEach(() => {
		liveState.status = 'connected';
		const installed = installFetchMock();
		mock = installed.mock;
		uninstall = installed.uninstall;
	});

	afterEach(() => uninstall());

	it('allows arrival exploration through a read-only catalog', async () => {
		const user = userEvent.setup();
		await renderChapter(mock);

		expect(await screen.findByRole('region', { name: 'Текущее действие главы: Прибытие' })).toHaveFocus();
		const roomButton = await screen.findByRole('button', { name: 'Осмотреть комнату' });
		await user.click(roomButton);
		expect(document.getElementById('chapter-room')).toHaveFocus();
		await user.click(screen.getByRole('button', { name: 'Посмотреть каталог' }));
		expect(await screen.findByRole('heading', { name: 'Каталог предметов комнаты' })).toBeInTheDocument();
		expect(screen.queryByRole('button', { name: /Предложить:/ })).not.toBeInTheDocument();
		expect(screen.getByText(/каталог доступен только для просмотра/)).toBeInTheDocument();
	});

	it('treats a disconnected live channel as offline and disables chapter mutations', async () => {
		liveState.status = 'disconnected';
		await renderChapter(mock);

		expect(await screen.findByText(/Вы вне сети/)).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Выбрать, что мне важно' })).toBeDisabled();
		expect(screen.getByRole('button', { name: 'Посмотреть каталог' })).toBeEnabled();
	});

	it('keeps a proposal no-debit and never renders proposer self-confirm', async () => {
		const user = userEvent.setup();
		revealWishes(mock);
		await renderChapter(mock);

		await screen.findByText('Ваши пожелания теперь открыты друг другу');
		await user.click(screen.getByRole('button', { name: 'Выбрать предмет для предложения' }));
		await user.click(screen.getByRole('button', { name: 'Предложить: Стол и кухня' }));

		const proposal = mock.chapter.view('alice')?.proposals.find((entry) => entry.status === 'pending');
		expect(proposal).toMatchObject({
			itemId: 'table-kitchen',
			quantity: 1,
			status: 'pending',
			expectedWorldVersion: (mock.chapter.view('alice')?.version ?? 0) - 1
		});
		expect(mock.chapter.view('alice')?.balance).toBe(1000);
		expect(await screen.findByRole('button', { name: 'Отозвать предложение' })).toBeInTheDocument();
		expect(screen.queryByRole('button', { name: 'Подтвердить покупку' })).not.toBeInTheDocument();
	});

	it('marks a pending proposal stale exactly when expectedWorldVersion+1 differs from current', async () => {
		revealWishes(mock);
		proposeTable(mock);
		advanceVersion(mock);
		await renderChapter(mock, 'bob');

		expect(await screen.findByText('Решение изменилось')).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Подтвердить покупку' })).toBeDisabled();
	});

	it('refetches the partner confirmation once and reflects the authoritative debit and room item', async () => {
		const user = userEvent.setup();
		revealWishes(mock);
		const proposalId = proposeTable(mock);
		await renderChapter(mock);

		await screen.findByText('Общее предложение');
		mock.chapter.decision({ ...command(mock, 'bob', 'confirm'), proposalId, kind: 'confirm' });
		await user.click(await screen.findByRole('button', { name: 'Обновить главу' }));

		await waitFor(() => expect(screen.getByText(/800 DV/)).toBeInTheDocument());
		expect(screen.getAllByText('Стол и кухня').length).toBeGreaterThan(0);
		expect(mock.chapter.view('alice')?.inventory).toEqual([{ itemId: 'table-kitchen', quantity: 1 }]);
	});

	it('lets only the proposal recipient decline without changing balance', async () => {
		const user = userEvent.setup();
		revealWishes(mock);
		proposeTable(mock);
		await renderChapter(mock, 'bob');

		await user.click(await screen.findByRole('button', { name: 'Отказаться без изменений' }));
		expect(await screen.findByText('Ваши пожелания теперь открыты друг другу')).toBeInTheDocument();
		expect(mock.chapter.view('bob')?.balance).toBe(1000);
		expect(mock.chapter.view('bob')?.proposals.at(-1)?.status).toBe('declined');
	});

	it('closes the proposal neutrally before suggesting another item', async () => {
		const user = userEvent.setup();
		revealWishes(mock);
		proposeTable(mock);
		await renderChapter(mock, 'bob');

		await user.click(await screen.findByRole('button', { name: 'Предложить другой предмет' }));
		expect(await screen.findByText('Что добавим сначала?')).toBeInTheDocument();
		expect(mock.chapter.view('bob')?.proposals.at(-1)?.status).toBe('declined');
		expect(mock.chapter.view('bob')?.balance).toBe(1000);
	});

	it('marks a finish recap stale exactly when recapVersion+1 differs from current', async () => {
		revealWishes(mock);
		mock.chapter.requestFinish(command(mock, 'alice', 'finish'));
		advanceVersion(mock);
		await renderChapter(mock, 'bob');

		expect(await screen.findByText('Состав дома изменился')).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Согласиться на завершение' })).toBeDisabled();
	});

	it.each(['alice', 'bob'] as const)('lets %s return from finish through the advertised valid action', async (actor) => {
		const user = userEvent.setup();
		revealWishes(mock);
		mock.chapter.requestFinish(command(mock, 'alice', 'finish'));
		await renderChapter(mock, actor);

		expect(mock.chapter.view(actor)?.finishRequest?.recapVersion).toBe((mock.chapter.view(actor)?.version ?? 0) - 1);
		await user.click(await screen.findByRole('button', { name: 'Вернуться к решениям' }));
		expect(await screen.findByText('Что добавим сначала?')).toBeInTheDocument();
		expect(mock.chapter.view(actor)?.finishRequest).toBeNull();
	});
});
