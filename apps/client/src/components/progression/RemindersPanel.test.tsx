import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { RemindersPanel } from './RemindersPanel';
import { installProgressionStub, ProgressionStub } from '../../test/progressionStub';
import { initI18n } from '../../i18n';
import type { ReminderItemView } from '@duovita/api-client';

async function renderPanel(locale: 'ru' | 'en'): Promise<QueryClient> {
	await initI18n(locale);
	const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
	render(
		<QueryClientProvider client={queryClient}>
			<MemoryRouter>
				<RemindersPanel />
			</MemoryRouter>
		</QueryClientProvider>
	);
	return queryClient;
}

function item(overrides: Partial<ReminderItemView>): ReminderItemView {
	return {
		deliveryId: 'delivery-1',
		kind: 'wishesPending',
		messageKey: 'reminder.wishesPending',
		chapterId: 'first-home-alice-bob',
		pendingItemId: 'pending-1',
		createdAtUtc: '2026-01-02T10:00:00Z',
		...overrides
	};
}

describe('RemindersPanel (T013)', () => {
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

	it('renders a persisted reminder with the explicit system identity (never a partner)', async () => {
		stub.settings = { optIn: true, ianaTimeZone: 'Europe/Moscow', quietStart: null, quietEnd: null, capPerPendingItem: 1 };
		stub.items = [item({})];
		await renderPanel('ru');
		await waitFor(() => expect(screen.getByText('Агент жизни (система)')).toBeDefined());
		expect(
			screen.getByText(
				'Напоминание от системы: в текущей главе остался ваш шаг — выбрать пожелания для общего дома.'
			)
		).toBeDefined();
		// No partner name, no pressure, no penalty copy anywhere in the item.
		expect(screen.queryByText(/партнёр ждёт|ждёт ваших|штраф|опозда/i)).toBeNull();
	});

	it('renders every approved reminder kind with its own neutral line', async () => {
		stub.settings = { optIn: true, ianaTimeZone: 'Europe/Moscow', quietStart: null, quietEnd: null, capPerPendingItem: 1 };
		stub.items = [
			item({}),
			item({ deliveryId: 'delivery-2', kind: 'proposalPending', messageKey: 'reminder.proposalPending', pendingItemId: 'pending-2' }),
			item({ deliveryId: 'delivery-3', kind: 'finishPending', messageKey: 'reminder.finishPending', pendingItemId: 'pending-3' })
		];
		await renderPanel('en');
		await waitFor(() => expect(screen.getAllByText('Life Agent (system)').length).toBeGreaterThan(0));
		expect(screen.getAllByText('Life Agent (system)')).toHaveLength(3);
		expect(
			screen.getByText(
				'A reminder from the system: your step remains in the current chapter — review the shared proposal.'
			)
		).toBeDefined();
		expect(
			screen.getByText(
				'A reminder from the system: your step remains in the current chapter — finish the chapter together.'
			)
		).toBeDefined();
	});

	it('uses the neutral generic line for an unknown kind or message key (no raw key dump)', async () => {
		stub.settings = { optIn: true, ianaTimeZone: 'Europe/Moscow', quietStart: null, quietEnd: null, capPerPendingItem: 1 };
		stub.items = [item({ kind: 'unknownKind', messageKey: 'reminder.fromTheVoid' })];
		await renderPanel('ru');
		await waitFor(() =>
			expect(
				screen.getByText('Напоминание от системы: в вашей общей истории остался незавершённый шаг.')
			).toBeDefined()
		);
		expect(screen.queryByText(/reminder\.fromTheVoid/)).toBeNull();
		expect(screen.queryByText(/unknownKind/)).toBeNull();
	});

	it('hides items while reminders are opted out and frames opting out as a normal setting', async () => {
		stub.items = [item({})];
		stub.settings = { optIn: false, ianaTimeZone: null, quietStart: null, quietEnd: null, capPerPendingItem: 1 };
		await renderPanel('ru');
		await waitFor(() =>
			expect(
				screen.getByText('Напоминания выключены. Это обычная настройка, и она не влияет на вашу историю.')
			).toBeDefined()
		);
		expect(screen.queryByText('Агент жизни (система)')).toBeNull();
		expect(screen.queryByRole('list')).toBeNull();
	});

	it('shows the quiet empty state when opted in with no deliveries', async () => {
		stub.settings = { optIn: true, ianaTimeZone: 'Europe/Moscow', quietStart: null, quietEnd: null, capPerPendingItem: 1 };
		await renderPanel('en');
		await waitFor(() => expect(screen.getByText('No reminders yet.')).toBeDefined());
	});
});
