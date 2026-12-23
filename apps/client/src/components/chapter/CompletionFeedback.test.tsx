import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../../test/render';
import { CompletionFeedback } from './CompletionFeedback';

/**
 * Feature #54 T012 unit coverage: the completion feedback control submits only the approved
 * choices, Skip never touches the wire, resubmission announces the latest-wins state, and the
 * 409/403 rejections retire the control with neutral localized copy (never raw detail).
 */
const putFeedback = vi.fn();

vi.mock('@duovita/api-client', async (importOriginal) => {
	const actual = await importOriginal<typeof import('@duovita/api-client')>();
	return {
		...actual,
		putApiChaptersChapterIdFeedback: (...args: unknown[]) => putFeedback(...args)
	};
});

function okAck(choice: string, state: string) {
	return { data: { chapterId: 'first-home-alice-bob', choice, state, submittedAtUtc: '2026-01-02T10:00:00Z' }, status: 200, headers: new Headers() };
}

describe('CompletionFeedback', () => {
	beforeEach(() => {
		putFeedback.mockReset();
		putFeedback.mockResolvedValue(okAck('another_chapter', 'recorded'));
	});

	it('offers exactly the three approved neutral choices in RU', async () => {
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		expect(screen.getByRole('heading', { name: 'Хотите ещё одну главу?' })).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Хочу ещё главу' })).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Пока нет' })).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Пропустить' })).toBeInTheDocument();
		expect(screen.getByText('Ответ хранится отдельно от переписки и никогда не показывается другому участнику.')).toBeInTheDocument();
		// No pre-filled answer: nothing implies an expected response.
		expect(screen.queryByRole('button', { pressed: true })).toBeNull();
	});

	it('submits a choice, shows the recorded state and allows changing it (latest wins)', async () => {
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		await waitFor(() => {
			expect(putFeedback).toHaveBeenCalledWith('first-home-alice-bob', { choice: 'another_chapter' }, expect.anything());
		});
		expect(await screen.findByText('Спасибо, ответ записан.')).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Хочу ещё главу' })).toHaveAttribute('aria-pressed', 'true');

		putFeedback.mockResolvedValue(okAck('not_now', 'changed'));
		await user.click(screen.getByRole('button', { name: 'Пока нет' }));
		await waitFor(() => {
			expect(putFeedback).toHaveBeenLastCalledWith('first-home-alice-bob', { choice: 'not_now' }, expect.anything());
		});
		expect(await screen.findByText('Ответ обновлён: учитывается последний выбранный вариант.')).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Пока нет' })).toHaveAttribute('aria-pressed', 'true');

		const headers = putFeedback.mock.calls[0]?.[2]?.headers as Record<string, string>;
		expect(headers['Idempotency-Key']).toBeTruthy();
	});

	it('never sends a request for Skip and confirms neutrally', async () => {
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		await user.click(screen.getByRole('button', { name: 'Пропустить' }));
		expect(await screen.findByText(/Хорошо — без ответа/)).toBeInTheDocument();
		expect(putFeedback).not.toHaveBeenCalled();
		// Non-blocking: the participant can still answer afterwards; nothing is locked.
		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		await waitFor(() => expect(putFeedback).toHaveBeenCalledTimes(1));
	});

	it.each([
		[409, 'chapter.complete.feedbackClosed', 'Ответы для этой главы уже закрыты — это ни на что не влияет.'],
		[403, 'chapter.complete.feedbackUnavailable', 'Сейчас ответ недоступен. Это не влияет на вашу главу.']
	])('maps a %i rejection to neutral localized copy and retires the control', async (status, _key, copy) => {
		const { ApiError } = await import('@duovita/api-client');
		putFeedback.mockRejectedValue(new ApiError(status as number, { title: 'Raw', status: status as number, detail: 'raw problem detail 42' }));
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		expect(await screen.findByText(copy)).toBeInTheDocument();
		// Raw problem detail never surfaces; the choice buttons are retired (control is neutral).
		expect(screen.queryByText(/raw problem detail 42/)).toBeNull();
		expect(screen.queryByRole('button', { name: 'Хочу ещё главу' })).toBeNull();
	});

	it('generates a fresh idempotency key per user action so the latest answer always wins (M2)', async () => {
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		expect(await screen.findByText('Спасибо, ответ записан.')).toBeInTheDocument();
		putFeedback.mockResolvedValue(okAck('not_now', 'changed'));
		await user.click(screen.getByRole('button', { name: 'Пока нет' }));
		expect(await screen.findByText('Ответ обновлён: учитывается последний выбранный вариант.')).toBeInTheDocument();
		putFeedback.mockResolvedValue(okAck('another_chapter', 'changed'));
		// Re-choosing the FIRST answer must never replay its old stored result.
		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		expect(await screen.findByText('Ответ обновлён: учитывается последний выбранный вариант.')).toBeInTheDocument();

		const calls = putFeedback.mock.calls;
		expect(calls.map((call) => (call[1] as { choice: string }).choice)).toEqual(['another_chapter', 'not_now', 'another_chapter']);
		const keys = calls.map((call) => (call[2] as { headers: Record<string, string> }).headers['Idempotency-Key']);
		expect(keys).toHaveLength(3);
		expect(new Set(keys).size).toBe(3);
	});

	it('reuses one idempotency key when the same choice is retried after a failed attempt', async () => {
		const { ApiError } = await import('@duovita/api-client');
		putFeedback.mockRejectedValueOnce(new ApiError(503, { title: 'Service Unavailable', status: 503, detail: 'The result is unknown.' }));
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'ru' });

		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		expect(await screen.findByText('Ответ не сохранён. Можно попробовать позже или просто пропустить.')).toBeInTheDocument();
		await user.click(screen.getByRole('button', { name: 'Хочу ещё главу' }));
		expect(await screen.findByText('Спасибо, ответ записан.')).toBeInTheDocument();

		const keys = putFeedback.mock.calls.map((call) => (call[2] as { headers: Record<string, string> }).headers['Idempotency-Key']);
		expect(keys).toHaveLength(2);
		expect(keys[0]).toBe(keys[1]);
	});

	it('renders the neutral EN copy for the recorded state', async () => {
		const user = userEvent.setup();
		await renderWithProviders(<CompletionFeedback chapterId="first-home-alice-bob" />, { locale: 'en' });

		await user.click(screen.getByRole('button', { name: "I'd play another chapter" }));
		expect(await screen.findByText('Thanks — your answer is recorded.')).toBeInTheDocument();
	});
});

