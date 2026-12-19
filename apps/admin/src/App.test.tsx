import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { installFetchMock, type MockApi } from '@duovita/api-client/testing';
import { AppRouter } from './App';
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
  });

  afterEach(() => {
    uninstall();
  });

  it('shows the read-only worlds view for the admin role', async () => {
    mock.loginAs('admin');
    renderAdminApp();

    expect(await screen.findByText('Миры и покупки')).toBeInTheDocument();
    expect(await screen.findByText('demo-world-1')).toBeInTheDocument();
    expect(screen.getByText('alice, bob')).toBeInTheDocument();
    expect(screen.getByText(/1\s000\sDV/)).toBeInTheDocument();
    expect(screen.getByText('Покупок нет')).toBeInTheDocument();
  });

  it('shows a clear 403 state for a non-admin session', async () => {
    mock.loginAs('alice');
    renderAdminApp();

    expect(await screen.findByText('Доступ запрещён (403)')).toBeInTheDocument();
    expect(screen.getByText('Для просмотра миров и покупок нужна роль администратора. Войдите как admin.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('maps an API 403 to the localized forbidden message even for an admin session', async () => {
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
    expect(screen.getByText('Детали: Admin role required.')).toBeInTheDocument();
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
