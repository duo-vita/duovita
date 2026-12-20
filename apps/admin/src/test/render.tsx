import type { ReactNode } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { initI18n, type Locale } from '../i18n';

interface RenderOptions {
  route?: string;
  locale?: Locale;
  /** Set false when rendering a component that owns its own router (AppRouter). */
  router?: boolean;
}

export async function renderWithProviders(ui: ReactNode, options: RenderOptions = {}) {
  const { route = '/', locale = 'ru', router = true } = options;
  await initI18n(locale);
  const queryClient = new QueryClient({
	defaultOptions: { queries: { retry: false }, mutations: { retry: false } }
  });
  const content = router ? <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter> : ui;
  const utils = render(<QueryClientProvider client={queryClient}>{content}</QueryClientProvider>);
  return { ...utils, queryClient };
}
