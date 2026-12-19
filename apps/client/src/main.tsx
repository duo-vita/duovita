import { QueryClientProvider } from '@tanstack/react-query';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { AppRouter } from './App';
import { initI18n } from './i18n';
import { createQueryClient } from './lib/queryClient';
import { usePreferencesStore } from './stores/preferencesStore';
import './styles/app.css';

async function bootstrap(): Promise<void> {
  await initI18n(usePreferencesStore.getState().locale);
  await usePreferencesStore.getState().hydrate();

  const container = document.getElementById('root');
  if (!container) throw new Error('Root element #root is missing');

  const queryClient = createQueryClient();
  createRoot(container).render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <AppRouter />
      </QueryClientProvider>
    </StrictMode>
  );
}

void bootstrap();
