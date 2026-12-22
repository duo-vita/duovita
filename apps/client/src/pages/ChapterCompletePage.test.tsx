import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ChapterContractState } from '@duovita/api-client/testing';
import { renderWithProviders } from '../test/render';
import { ChapterCompletePage } from './ChapterCompletePage';

vi.mock('../components/world/ApartmentGame', () => ({
  ApartmentGame: () => <div aria-label="chapter scene" />
}));

describe('ChapterCompletePage', () => {
	it('presents a no-purchase completion as a deliberate savings-only home', async () => {
		const state = new ChapterContractState();
		state.submitWishes({ actor: 'alice', expectedVersion: state.view('alice')!.version, idempotencyKey: 'a-wishes', selectionIds: [], reserveBudget: true, reasons: {}, draftVersion: 1 });
		state.submitWishes({ actor: 'bob', expectedVersion: state.view('bob')!.version, idempotencyKey: 'b-wishes', selectionIds: [], reserveBudget: true, reasons: {}, draftVersion: 1 });
		state.requestFinish({ actor: 'alice', expectedVersion: state.view('alice')!.version, idempotencyKey: 'finish' });
		state.agreeFinish({ actor: 'bob', expectedVersion: state.view('bob')!.version, idempotencyKey: 'agree' });
		const chapter = state.view('alice');
		if (!chapter) throw new Error('completed chapter fixture missing');

		await renderWithProviders(<ChapterCompletePage chapter={chapter} locale="ru" />, { route: '/' });

		expect(screen.getByRole('heading', { name: 'Ваш первый дом' })).toHaveFocus();
		expect(screen.getByText('Весь бюджет сохранён — это тоже завершённый дом.')).toBeInTheDocument();
		expect(screen.getByText(/1\s000 DV/)).toBeInTheDocument();

		const user = userEvent.setup();
		const privateChoice = screen.getByRole('button', { name: 'Хочу ещё главу' });
		await user.click(privateChoice);
		expect(privateChoice).toHaveAttribute('aria-pressed', 'true');
		expect(screen.getByText(/не сохраняется и не отправляется/)).toBeInTheDocument();
	});
});
