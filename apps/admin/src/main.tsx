import { QueryClientProvider } from '@tanstack/react-query';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { AppRouter } from './App';
import { initI18n } from './i18n';
import { bindDocumentMetadata } from './lib/documentMetadata';
import { createQueryClient } from './lib/queryClient';
import { useAdminPreferencesStore } from './stores/preferencesStore';
import './styles/app.css';

async function bootstrap(): Promise<void> {
  await initI18n(useAdminPreferencesStore.getState().locale);
  await useAdminPreferencesStore.getState().hydrate();
  bindDocumentMetadata();

  const container = document.getElementById('root');
  if (!container) throw new Error('Root element #root is missing');

  createRoot(container).render(
    <StrictMode>
      <QueryClientProvider client={createQueryClient()}>
        <AppRouter />
      </QueryClientProvider>
    </StrictMode>
  );
}

void bootstrap();
