import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { DEMO_WORLD_ID, installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { AppRouter } from './App';
import { ADMIN_THEME_KEY } from './stores/preferencesStore';
import { AdminLoginPage } from './pages/AdminLoginPage';
import { renderWithProviders } from './test/render';

function renderAdminApp() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return renderWithProviders(
	<QueryClientProvider client={queryClient}>
	  <AppRouter />
	</QueryClientProvider>,
	{ route: '/', router: false }
  );
}

describe('admin console', () => {
  let mock: MockApi;
  let uninstall: () => void;

  beforeEach(() => {
	const installed = installFetchMock();
	mock = installed.mock;
	uninstall = installed.uninstall;
	window.localStorage.removeItem(ADMIN_THEME_KEY);
  });

  afterEach(() => {
	uninstall();
	window.history.replaceState({}, '', '/');
  });

  it('shows the read-only worlds view for the admin role', async () => {
	mock.loginAs('admin');
	renderAdminApp();

	expect(await screen.findByText('Миры и покупки')).toBeInTheDocument();
	expect(await screen.findByText('demo-world-1')).toBeInTheDocument();
	expect(screen.getByText('alice, bob')).toBeInTheDocument();
	expect(screen.getByText(/1\s000\sDV/)).toBeInTheDocument();
	expect(screen.getByText('Покупок нет')).toBeInTheDocument();
	expect(screen.getByText('Версия')).toBeInTheDocument();
	expect(screen.getByText('ID мира')).toBeInTheDocument();
  });

  it('exposes the horizontally scrolling table as a labelled, keyboard-reachable region', async () => {
	mock.loginAs('admin');
	renderAdminApp();

	const region = await screen.findByRole('region', { name: 'Таблица миров и покупок, прокручивается по горизонтали' });
	expect(region.getAttribute('tabindex')).toBe('0');
	expect(region.getAttribute('aria-describedby')).toBe('admin-worlds-scroll-hint');
	expect(
	  screen.getByText(/Таблица прокручивается по горизонтали: стрелки влево и вправо/)
	).toBeInTheDocument();
	expect(within(region).getByRole('table', { name: 'Миры и покупки' })).toBeInTheDocument();
  });

  it('shows the localized catalog name instead of a raw item id', async () => {
	mock.loginAs('admin');
	mock.state.propose({
	  worldId: DEMO_WORLD_ID,
	  itemId: 'groceries',
	  quantity: 2,
	  proposedBy: 'alice',
	  idempotencyKey: 'admin-test-propose-1'
	});
	renderAdminApp();

	expect(await screen.findByText('1 покупка')).toBeInTheDocument();
	expect(await screen.findByText('Продукты — 2 шт.')).toBeInTheDocument();
	expect(screen.queryByText('groceries')).toBeNull();
  });

  it('shows a clear 403 state with a page heading for a non-admin session', async () => {
	mock.loginAs('alice');
	renderAdminApp();

	expect(await screen.findByRole('heading', { level: 1, name: 'Доступ запрещён (403)' })).toBeInTheDocument();
	expect(screen.getByText('Для просмотра миров и покупок нужна роль администратора. Войдите как admin.')).toBeInTheDocument();
	expect(screen.queryByRole('table')).toBeNull();
  });

  it('maps an API 403 to the localized forbidden message and keeps the raw detail technical', async () => {
	mock.loginAs('admin');
	const originalHandle = mock.handle.bind(mock);
	vi.spyOn(mock, 'handle').mockImplementation(async (request) => {
	  if (request.url.endsWith('/api/admin/worlds')) {
		return {
		  status: 403,
		  body: { title: 'Forbidden', status: 403, detail: 'Admin role required.', traceId: null, errors: null },
		  headers: { 'content-type': 'application/json' }
		};
	  }
	  return originalHandle(request);
	});

	renderAdminApp();
	expect(await screen.findByText('Доступ запрещён: у этой учётной записи нет прав администратора.')).toBeInTheDocument();
	expect(screen.getByText(/Запрос не выполнен\. Повторите попытку/)).toBeInTheDocument();
	const technical = screen.getByText('Технические детали').closest('details');
	expect(technical).not.toBeNull();
	expect(within(technical as HTMLElement).getByText('Admin role required.')).toBeInTheDocument();
	expect(screen.queryByText(/Детали: Admin role required\./)).toBeNull();
  });

  it('localizes the 403 state in English', async () => {
	mock.loginAs('alice');
	const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
	await renderWithProviders(
	  <QueryClientProvider client={queryClient}>
		<AppRouter />
	  </QueryClientProvider>,
	  { route: '/', locale: 'en', router: false }
	);

	expect(await screen.findByText('Access denied (403)')).toBeInTheDocument();
	expect(screen.getByText(/requires the administrator role/)).toBeInTheDocument();
  });

  it('renders a localized 404 page for unknown routes instead of a router developer error', async () => {
	window.history.replaceState({}, '', '/no-such-page');
	renderAdminApp();

	expect(await screen.findByRole('heading', { level: 1, name: 'Страница не найдена (404)' })).toBeInTheDocument();
	expect(screen.getByText(/Такой страницы в консоли нет/)).toBeInTheDocument();
	expect(screen.getByRole('button', { name: 'К списку миров' })).toBeInTheDocument();
	expect(screen.queryByText(/Unexpected Application Error!/i)).toBeNull();
  });

  it('switches the console to the dark theme from the header and persists the choice', async () => {
	const user = userEvent.setup();
	renderAdminApp();

	const toggle = await screen.findByRole('button', { name: 'Переключить на тёмную тему' });
	await user.click(toggle);

	await waitFor(() => expect(document.documentElement.getAttribute('data-theme')).toBe('dark'));
	expect(window.localStorage.getItem(ADMIN_THEME_KEY)).toBe('dark');
	expect(screen.getByRole('button', { name: 'Переключить на светлую тему' })).toBeInTheDocument();
	document.documentElement.setAttribute('data-theme', 'light');
  });

  it('logs in as admin from the admin login screen', async () => {
	const user = userEvent.setup();
	await renderWithProviders(
	  <Routes>
		<Route path="/login" element={<AdminLoginPage />} />
	  </Routes>,
	  { route: '/login' }
	);

	expect(screen.getByText('Вход в админ-консоль')).toBeInTheDocument();
	expect(screen.getByText('Роль: администратор')).toBeInTheDocument();
	await user.click(screen.getByRole('button', { name: 'Продолжить' }));

	await waitFor(() => {
	  const loginCall = mock.calls.find((call) => call.url.endsWith('/api/auth/login'));
	  expect(loginCall?.body).toEqual({ userName: 'admin' });
	});
  });
});
