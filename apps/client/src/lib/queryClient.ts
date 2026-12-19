import { QueryClient } from '@tanstack/react-query';
import { isApiError } from './problem';

/** Shared query client: retries only transient failures, never 4xx contract errors. */
export function createQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 10_000,
        refetchOnWindowFocus: false,
        retry: (failureCount, error) => {
          if (isApiError(error) && error.status >= 400 && error.status < 500) return false;
          return failureCount < 2;
        }
      },
      mutations: {
        retry: false
      }
    }
  });
}
