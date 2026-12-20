import type { ReactNode } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { initI18n, type Locale } from '../i18n';

interface RenderOptions {
  route?: string;
  /** Router `location.state` seeded for the initial entry (e.g. a redirect reason). */
  routerState?: unknown;
  locale?: Locale;
  /** Set false when rendering a component that owns its own router (AppRouter). */
  router?: boolean;
}

/** Renders with i18n, a fresh query client and an in-memory router. */
export async function renderWithProviders(ui: ReactNode, options: RenderOptions = {}) {
  const { route = '/', routerState = null, locale = 'ru', router = true } = options;
  await initI18n(locale);
  const queryClient = new QueryClient({
	defaultOptions: { queries: { retry: false }, mutations: { retry: false } }
  });
  const content = router ? (
	<MemoryRouter initialEntries={[{ pathname: route, state: routerState }]}>{ui}</MemoryRouter>
  ) : (
	ui
  );
  const utils = render(<QueryClientProvider client={queryClient}>{content}</QueryClientProvider>);
  return { ...utils, queryClient };
}
