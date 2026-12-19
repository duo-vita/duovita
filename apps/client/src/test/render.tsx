import type { ReactNode } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { initI18n, type Locale } from '../i18n';

interface RenderOptions {
  route?: string;
  locale?: Locale;
}

/** Renders with i18n, a fresh query client and an in-memory router. */
export async function renderWithProviders(ui: ReactNode, options: RenderOptions = {}) {
  const { route = '/', locale = 'ru' } = options;
  await initI18n(locale);
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } }
  });
  const utils = render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
    </QueryClientProvider>
  );
  return { ...utils, queryClient };
}
