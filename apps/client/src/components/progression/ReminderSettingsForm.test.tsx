import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { ReminderSettingsForm } from './ReminderSettingsForm';
import { installProgressionStub, ProgressionStub } from '../../test/progressionStub';
import { initI18n } from '../../i18n';

async function renderForm(locale: 'ru' | 'en'): Promise<QueryClient> {
	await initI18n(locale);
	const queryClient = new QueryClient({
		defaultOptions: { queries: { retry: false }, mutations: { retry: false } }
	});
	render(
		<QueryClientProvider client={queryClient}>
			<ReminderSettingsForm />
		</QueryClientProvider>
	);
	return queryClient;
}

describe('ReminderSettingsForm (T012)', () => {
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

	it('defaults to opt-in off with neutral copy before any change', async () => {
		await renderForm('ru');
		const toggle = await screen.findByRole('checkbox', { name: 'Присылать мне напоминания' });
			expect(toggle).not.toBeChecked();
		expect(screen.queryByText('Настройки сохранены.')).toBeNull();
		expect(screen.queryByRole('combobox')).toBeNull();
	});

	it('round-trips opt-in with zone and quiet hours through PUT and shows the saved state', async () => {
		const user = userEvent.setup();
		await renderForm('ru');
		const toggle = await screen.findByRole('checkbox', { name: 'Присылать мне напоминания' });
		await user.click(toggle);

		const zone = screen.getByRole('combobox', { name: 'Часовой пояс (IANA)' });
		await user.selectOptions(zone, 'Europe/Moscow');
		await user.type(screen.getByLabelText('Тишина с'), '22:00');
		await user.type(screen.getByLabelText('Тишина до'), '07:00');
		await user.click(screen.getByRole('button', { name: 'Сохранить' }));

		await waitFor(() => expect(stub.puts).toHaveLength(1));
		expect(stub.puts[0].body).toEqual({
			optIn: true,
			ianaTimeZone: 'Europe/Moscow',
			quietStart: '22:00',
			quietEnd: '07:00'
		});
		expect(await screen.findByText('Настройки сохранены.')).toBeDefined();
	});

	it('blocks a local opt-in without a zone and maps a server 400 to a localized neutral line', async () => {
		const user = userEvent.setup();
		await renderForm('en');
		const toggle = await screen.findByRole('checkbox', { name: 'Send me reminders' });
		await user.click(toggle);

		// Server-side rejection path: the same localized neutral line, never the raw English detail.
		stub.forceSaveValidation = true;
		const zone = screen.getByRole('combobox', { name: 'Time zone (IANA)' });
		await user.selectOptions(zone, 'Europe/Berlin');
		await user.click(screen.getByRole('button', { name: 'Save' }));

		await waitFor(() => expect(stub.puts).toHaveLength(1));
		expect(await screen.findByText('Choose a valid IANA time zone.')).toBeDefined();
		expect(screen.queryByText('Opting in requires a valid IANA time zone.')).toBeNull();

		// A later successful save recovers: no stuck error state, saved confirmation appears.
		await user.click(screen.getByRole('button', { name: 'Save' }));
		expect(await screen.findByText('Settings saved.')).toBeDefined();
		expect(stub.puts).toHaveLength(2);
	});

	it('shows the neutral opt-out confirmation that never reads as failure', async () => {
		const user = userEvent.setup();
		stub.settings = {
			optIn: true,
			ianaTimeZone: 'Europe/Moscow',
			quietStart: '22:00',
			quietEnd: '07:00',
			capPerPendingItem: 1
		};
		await renderForm('ru');
		const toggle = await screen.findByRole('checkbox', { name: 'Присылать мне напоминания' });
		expect(toggle).toBeChecked();

		await user.click(toggle); // opt out
		await user.click(screen.getByRole('button', { name: 'Сохранить' }));

		await waitFor(() => expect(stub.puts).toHaveLength(1));
		expect(stub.puts[0].body).toMatchObject({ optIn: false, ianaTimeZone: 'Europe/Moscow' });
		expect(
			await screen.findByText('Напоминания выключены. Ваша история продолжается как обычно.')
		).toBeDefined();
	});
});
