import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ChapterContractState } from '@duovita/api-client/testing';
import { renderWithProviders } from '../test/render';
import { ChapterCompletePage } from './ChapterCompletePage';

vi.mock('../components/world/ApartmentGame', () => ({
  ApartmentGame: () => <div aria-label="chapter scene" />
}));

const putFeedback = vi.fn();
vi.mock('@duovita/api-client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@duovita/api-client')>();
  return {
    ...actual,
    putApiChaptersChapterIdFeedback: (...args: unknown[]) => putFeedback(...args)
  };
});

describe('ChapterCompletePage', () => {
	it('presents a no-purchase completion as a deliberate savings-only home', async () => {
		const state = new ChapterContractState();
		state.submitWishes({ actor: 'alice', expectedVersion: state.view('alice')!.version, idempotencyKey: 'a-wishes', selectionIds: [], reserveBudget: true, reasons: {}, draftVersion: 1 });
		state.submitWishes({ actor: 'bob', expectedVersion: state.view('bob')!.version, idempotencyKey: 'b-wishes', selectionIds: [], reserveBudget: true, reasons: {}, draftVersion: 1 });
		state.requestFinish({ actor: 'alice', expectedVersion: state.view('alice')!.version, idempotencyKey: 'finish' });
		state.agreeFinish({ actor: 'bob', expectedVersion: state.view('bob')!.version, idempotencyKey: 'agree' });
		const chapter = state.view('alice');
		if (!chapter) throw new Error('completed chapter fixture missing');

		putFeedback.mockResolvedValue({
			data: { chapterId: chapter.chapterId, choice: 'another_chapter', state: 'recorded', submittedAtUtc: '2026-01-02T10:00:00Z' },
			status: 200,
			headers: new Headers()
		});

		await renderWithProviders(<ChapterCompletePage chapter={chapter} locale="ru" />, { route: '/' });

		expect(screen.getByRole('heading', { name: 'Ваш первый дом' })).toHaveFocus();
		expect(screen.getByText('Весь бюджет сохранён — это тоже завершённый дом.')).toBeInTheDocument();
		expect(screen.getByText(/1\s000 DV/)).toBeInTheDocument();

		const user = userEvent.setup();
		const privateChoice = screen.getByRole('button', { name: 'Хочу ещё главу' });
		await user.click(privateChoice);
		await screen.findByText('Спасибо, ответ записан.');
		expect(putFeedback).toHaveBeenCalledWith('first-home-alice-bob', { choice: 'another_chapter' }, expect.anything());
	});
});

