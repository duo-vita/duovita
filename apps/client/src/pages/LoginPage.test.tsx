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

  it('switches copy to English', async () => {
    const { uninstall: restore } = installFetchMock();
    uninstall = restore;
    await renderWithProviders(<LoginPage />, { route: '/login', locale: 'en' });
    expect(screen.getByText('Demo sign-in')).toBeInTheDocument();
    expect(screen.getByText('Alice')).toBeInTheDocument();
  });
});
