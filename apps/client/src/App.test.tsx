import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { AppRouter } from './App';
import { LoginPage } from './pages/LoginPage';
import { renderWithProviders } from './test/render';

function renderApp() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return renderWithProviders(
	<QueryClientProvider client={queryClient}>
	  <AppRouter />
	</QueryClientProvider>,
	{ router: false }
  );
}

describe('client router guards', () => {
  let mock: MockApi;
  let uninstall: () => void;

  beforeEach(() => {
	const installed = installFetchMock();
	mock = installed.mock;
	uninstall = installed.uninstall;
	window.history.replaceState({}, '', '/');
  });

  afterEach(() => {
	uninstall();
	window.history.replaceState({}, '', '/');
  });

  it('explains a session-expired redirect on the login page instead of redirecting silently', async () => {
	// No session cookie: the guard redirects to /login with a reason.
	window.history.replaceState({}, '', '/worlds/demo-world-1');
	renderApp();

	const notice = await screen.findByText('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
	expect(notice.closest('[role="status"]')).not.toBeNull();
	expect(screen.getByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
	expect(window.location.pathname).toBe('/login');
  });

  it('does not show the session-expired notice on a direct visit to /login', async () => {
	const user = userEvent.setup();
	window.history.replaceState({}, '', '/login');
	renderApp();

	expect(await screen.findByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
	expect(screen.queryByText(/Сессия истекла/)).toBeNull();

	// Retry path: the login form itself is the retry control.
	await user.click(screen.getByRole('button', { name: 'Продолжить' }));
	expect(await screen.findByRole('heading', { level: 1, name: 'Ваши миры' })).toBeInTheDocument();
  });

  it('renders the localized 18+ notice on the login page', async () => {
	window.history.replaceState({}, '', '/login');
	renderApp();

	expect(await screen.findByText(/только для взрослых/)).toBeInTheDocument();
	expect(screen.getByText('Только для совершеннолетних')).toBeInTheDocument();
  });

  it('renders a localized 404 page with an h1 for unknown routes', async () => {
	mock.loginAs('alice');
	window.history.replaceState({}, '', '/no-such-page');
	renderApp();

	expect(await screen.findByRole('heading', { level: 1, name: 'Страница не найдена (404)' })).toBeInTheDocument();
	expect(screen.getByText(/Похоже, адрес изменился/)).toBeInTheDocument();
	expect(screen.getByRole('link', { name: 'На главную' })).toBeInTheDocument();
  });

  it('renders the session-expired notice from router state on a standalone login route', async () => {
	await renderWithProviders(
	  <Routes>
		<Route path="/login" element={<LoginPage />} />
	  </Routes>,
	  { route: '/login', routerState: { reason: 'session-expired' } }
	);

	const status = screen.getByRole('status');
	expect(status).toHaveTextContent('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
	expect(within(status).queryByText(/только для взрослых/)).toBeNull();
  });
});
