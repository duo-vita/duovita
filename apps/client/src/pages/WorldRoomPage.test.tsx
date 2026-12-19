import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { WorldRoomPage } from './WorldRoomPage';
import { renderWithProviders } from '../test/render';

vi.mock('../hooks/useWorldLiveUpdates', () => ({
  useWorldLiveUpdates: () => 'disconnected'
}));

vi.mock('../game/useApartmentGame', () => ({
  useApartmentGame: () => ({ containerRef: { current: null }, apiRef: { current: null } })
}));

function renderRoom() {
  return renderWithProviders(
	<Routes>
	  <Route path="/worlds/:worldId" element={<WorldRoomPage />} />
	</Routes>,
	{ route: '/worlds/demo-world-1' }
  );
}

describe('WorldRoomPage', () => {
  let mock: MockApi;
  let uninstall: () => void;

  beforeEach(() => {
	const installed = installFetchMock();
	mock = installed.mock;
	uninstall = installed.uninstall;
  });

  afterEach(() => {
	uninstall();
  });

  it('proposes without debiting and shows exactly one debit after partner confirmation', async () => {
	const user = userEvent.setup();
	mock.loginAs('alice');

	await renderRoom();

	expect(await screen.findByText(/1\s000\sDV/)).toBeInTheDocument();
	expect(screen.getByText('Участники мира')).toBeInTheDocument();

	const flowers = screen.getByText('Цветы').closest('li');
	expect(flowers).not.toBeNull();
	const proposeButton = within(flowers as HTMLElement).getByRole('button', { name: 'Предложить: Цветы' });
	await user.click(proposeButton);

	const dialog = screen.getByRole('dialog');
	expect(within(dialog).getByRole('heading', { name: 'Предложить покупку' })).toBeInTheDocument();
	const quantity = within(dialog).getByLabelText('Количество');
	await user.clear(quantity);
	await user.type(quantity, '2');
	await user.click(within(dialog).getByRole('button', { name: 'Предложить покупку' }));

	await waitFor(() => {
	  expect(mock.calls.some((call) => call.method === 'POST' && call.url.endsWith('/purchases'))).toBe(true);
	});
	const proposal = mock.state.purchases[0];
	expect(proposal).toMatchObject({ itemId: 'flowers', quantity: 2, status: 'proposed', proposedBy: 'alice' });

	expect(await screen.findByText(/2 шт\./)).toBeInTheDocument();
	// A proposal never debits.
	expect(screen.getByText(/1\s000\sDV/)).toBeInTheDocument();
	expect(screen.queryByRole('button', { name: /^Подтвердить покупку/ })).toBeNull();
	expect(screen.getByText('Предложение отправлено партнёру')).toBeInTheDocument();

	// The partner confirms outside this session.
	mock.state.confirm({
	  worldId: 'demo-world-1',
	  purchaseId: proposal.purchaseId,
	  confirmedBy: 'bob',
	  idempotencyKey: 'partner-confirm-1'
	});
	await user.click(screen.getByRole('button', { name: 'Обновить данные' }));

	expect(await screen.findByText(/760\sDV/)).toBeInTheDocument();
	expect(screen.getByText('Подтверждено')).toBeInTheDocument();
	expect(screen.getByText(/Подтвердил\(а\) Боб/)).toBeInTheDocument();

	// A retry with the same idempotency key must not debit twice.
	const budgetAfterRetry = mock.state.world.budget;
	mock.state.confirm({
	  worldId: 'demo-world-1',
	  purchaseId: proposal.purchaseId,
	  confirmedBy: 'bob',
	  idempotencyKey: 'partner-confirm-1'
	});
	expect(mock.state.world.budget).toBe(budgetAfterRetry);
  });

  it('shows the localized 403 state with a page heading for the outsider', async () => {
	mock.loginAs('mallory');
	await renderRoom();
	expect(
	  await screen.findByRole('heading', { level: 1, name: 'Нет доступа к этому миру (403)' })
	).toBeInTheDocument();
	expect(screen.getByText('Участие в мире разрешено только двум его участникам.')).toBeInTheDocument();
	expect(screen.getByRole('button', { name: 'На главную' })).toBeInTheDocument();
	expect(screen.queryByRole('table')).toBeNull();
  });

  it('renders the inventory empty state when the world has no items', async () => {
	mock.loginAs('alice');
	await renderRoom();
	expect(await screen.findByText('Пока пусто')).toBeInTheDocument();
  });
});
