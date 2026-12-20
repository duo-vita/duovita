import { afterEach, describe, expect, it } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { installFetchMock } from '@duovita/api-client/testing';
import { LoginPage } from './LoginPage';
import { renderWithProviders } from '../test/render';

describe('LoginPage', () => {
  let uninstall: () => void;

  afterEach(() => {
    uninstall?.();
    window.sessionStorage.clear();
  });

  it('renders both participants and submits the selected synthetic user', async () => {
    const user = userEvent.setup();
    const { mock, uninstall: restore } = installFetchMock();
    uninstall = restore;

    await renderWithProviders(<LoginPage />, { route: '/login' });
    expect(screen.getByText('Алиса')).toBeInTheDocument();
    expect(screen.getByText('Боб')).toBeInTheDocument();
    expect(screen.getByText(/Пароли не нужны/)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Продолжить' }));

    await waitFor(() => {
      expect(mock.calls.some((call) => call.method === 'POST' && call.url.endsWith('/api/auth/login'))).toBe(true);
    });
    const loginCall = mock.calls.find((call) => call.url.endsWith('/api/auth/login'));
    expect(loginCall?.body).toEqual({ userName: 'alice' });
  });

  it('can sign in as bob through the radio group', async () => {
    const user = userEvent.setup();
    const { mock, uninstall: restore } = installFetchMock();
    uninstall = restore;

    await renderWithProviders(<LoginPage />, { route: '/login' });
    await user.click(screen.getByRole('radio', { name: /Боб/ }));
    await user.click(screen.getByRole('button', { name: 'Продолжить' }));

    await waitFor(() => {
      const loginCall = mock.calls.find((call) => call.url.endsWith('/api/auth/login'));
      expect(loginCall?.body).toEqual({ userName: 'bob' });
    });
  });

  it('shows a localized error when the session cannot start', async () => {
    const user = userEvent.setup();
    const { mock, uninstall: restore } = installFetchMock();
    uninstall = restore;
    mock.failLogin = true;

    await renderWithProviders(<LoginPage />, { route: '/login' });
    await user.click(screen.getByRole('button', { name: 'Продолжить' }));

    expect(await screen.findByText('Не удалось войти. Попробуйте ещё раз.')).toBeInTheDocument();
    // The raw server detail never appears as primary copy; it stays inside the technical details.
    expect(screen.getByText(/Действие не выполнено\./)).toBeInTheDocument();
    const technical = screen.getByText('Технические детали').closest('details');
    expect(technical).not.toBeNull();
    expect(within(technical as HTMLElement).getByText('Unknown synthetic user.')).toBeInTheDocument();
    expect(screen.queryByText(/Детали: Unknown synthetic user\./)).toBeNull();
  });

  it('does not tell a first-time visitor that a session expired', async () => {
    const { mock, uninstall: restore } = installFetchMock();
    uninstall = restore;

    await renderWithProviders(<LoginPage />, { route: '/login' });
    expect(await screen.findByRole('heading', { level: 1, name: 'Вход в демо' })).toBeInTheDocument();
    // The anonymous session check (401) is the normal state of a first visit, not an expiry.
    await waitFor(() => {
      expect(mock.calls.some((call) => call.url.endsWith('/api/auth/me'))).toBe(true);
    });
    expect(screen.queryByText(/Сессия истекла/)).toBeNull();
    expect(screen.queryByRole('status')).toBeNull();
  });

  it('tells a visitor whose earlier session was invalidated that it expired, once', async () => {
    const { uninstall: restore } = installFetchMock();
    uninstall = restore;
    // This tab signed in earlier (App.test.tsx covers the full flow); the server session has since
    // been invalidated and the page reloaded, so only the tab marker remembers it.
    window.sessionStorage.setItem('duovita.session.seen', '1');

    await renderWithProviders(<LoginPage />, { route: '/login' });
    const status = await screen.findByRole('status');
    expect(status).toHaveTextContent('Сессия истекла. Войдите снова, чтобы вернуться в мир.');
    // The notice is consumed: it is not repeated on the next load of /login.
    expect(window.sessionStorage.getItem('duovita.session.seen')).toBeNull();
  });

  it('switches copy to English', async () => {
    const { uninstall: restore } = installFetchMock();
    uninstall = restore;
    await renderWithProviders(<LoginPage />, { route: '/login', locale: 'en' });
    expect(screen.getByText('Demo sign-in')).toBeInTheDocument();
    expect(screen.getByText('Alice')).toBeInTheDocument();
  });
});
