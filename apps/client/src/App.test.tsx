import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { AppRouter } from './App';
import { queryKeys } from './api/queries';
import { LoginPage } from './pages/LoginPage';
import { renderWithProviders } from './test/render';

/** Renders the real router (createBrowserRouter on window.history). */
async function renderApp() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const utils = await renderWithProviders(
    <QueryClientProvider client={queryClient}>
      <AppRouter />
    </QueryClientProvider>,
    { router: false }
  );
  return { ...utils, queryClient };
}

/** Ends the server-side session behind the client's back (revoked cookie), without a client sign-out. */
async function revokeServerSession(): Promise<void> {
  await fetch('/api/auth/logout', { method: 'POST' });
}

describe('client router guards', () => {
  let mock: MockApi;
  let uninstall: () => void;

  beforeEach(() => {
    const installed = installFetchMock();
    mock = installed.mock;
    uninstall = installed.uninstall;
    window.history.replaceState({}, '', '/');
    window.sessionStorage.clear();
  });

  afterEach(() => {
    uninstall();
    window.history.replaceState({}, '', '/');
    window.sessionStorage.clear();
  });

  it('redirects a first-time visitor from a protected route without claiming the session expired', async () => {
    // No session cookie and no earlier session in this tab: nothing can have expired.
    window.history.replaceState({}, '', '/worlds/demo-world-1');
    await renderApp();

    expect(await screen.findByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
    expect(screen.queryByText(/Сессия истекла/)).toBeNull();
    expect(screen.queryByRole('status')).toBeNull();
  });

  it('explains an ended session after a successful load instead of redirecting silently', async () => {
    mock.loginAs('alice');
    window.history.replaceState({}, '', '/');
    const { queryClient } = await renderApp();
    expect(await screen.findByRole('heading', { level: 1, name: 'Ваши миры' })).toBeInTheDocument();
    expect(window.sessionStorage.getItem('duovita.session.seen')).toBe('1');

    // The server-side session ends and the client re-checks it: the previous response was
    // authenticated, the new one is 401 — a real expiry, not a first visit.
    await revokeServerSession();
    await queryClient.invalidateQueries({ queryKey: queryKeys.session });

    const notice = await screen.findByText('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
    expect(notice.closest('[role="status"]')).not.toBeNull();
    expect(screen.getByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/login');
  });

  it('explains an ended session after a full reload, when only the tab marker remembers it', async () => {
    mock.loginAs('alice');
    window.history.replaceState({}, '', '/');
    const first = await renderApp();
    expect(await screen.findByRole('heading', { level: 1, name: 'Ваши миры' })).toBeInTheDocument();

    // Full reload: the page and the query cache are gone; the server session ended meanwhile.
    await revokeServerSession();
    first.unmount();
    await renderApp();

    const notice = await screen.findByText('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
    expect(notice.closest('[role="status"]')).not.toBeNull();
    expect(window.location.pathname).toBe('/login');
    // Delivered once: the marker is consumed by the passive effect that follows the notice's commit;
    // `findByText` can observe the commit before that effect runs, so wait for the consumption.
    await waitFor(() => {
      expect(window.sessionStorage.getItem('duovita.session.seen')).toBeNull();
    });
  });

  it('does not repeat the expired notice after a reload of /login', async () => {
    mock.loginAs('alice');
    window.history.replaceState({}, '', '/');
    const first = await renderApp();
    expect(await screen.findByRole('heading', { level: 1, name: 'Ваши миры' })).toBeInTheDocument();
    await revokeServerSession();
    await first.queryClient.invalidateQueries({ queryKey: queryKeys.session });
    await screen.findByText('Сессия истекла. Войдите снова, чтобы вернуться в мир.');

    // The redirect reason came from history.state, which browsers keep across reloads; the page
    // must consume it instead of leaving it in the history entry (same passive effect as above).
    await waitFor(() => {
      expect((window.history.state as { usr?: unknown } | null)?.usr ?? null).toBeNull();
      expect(window.sessionStorage.getItem('duovita.session.seen')).toBeNull();
    });

    first.unmount();
    const second = await renderApp();
    expect(await screen.findByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
    await waitFor(() => {
      expect(second.queryClient.getQueryState(queryKeys.session)?.status).toBe('error');
    });
    expect(screen.queryByText(/Сессия истекла/)).toBeNull();
    expect(screen.queryByRole('status')).toBeNull();
  });

  it('does not show the session-expired notice on a direct visit to /login', async () => {
    const user = userEvent.setup();
    window.history.replaceState({}, '', '/login');
    await renderApp();

    expect(await screen.findByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
    expect(screen.queryByText(/Сессия истекла/)).toBeNull();

    // Retry path: the login form itself is the retry control.
    await user.click(screen.getByRole('button', { name: 'Продолжить' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Ваши миры' })).toBeInTheDocument();
  });

  it('renders the localized 18+ notice on the login page', async () => {
    window.history.replaceState({}, '', '/login');
    await renderApp();

    expect(await screen.findByText(/только для взрослых/)).toBeInTheDocument();
    expect(screen.getByText('Только для совершеннолетних')).toBeInTheDocument();
  });

  it('renders a localized 404 page with an h1 for unknown routes', async () => {
    mock.loginAs('alice');
    window.history.replaceState({}, '', '/no-such-page');
    await renderApp();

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
