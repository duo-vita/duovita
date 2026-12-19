import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  getApiAuthMe,
  getApiCatalog,
  getApiWorlds,
  getApiWorldsWorldId,
  getApiWorldsWorldIdPurchases,
  unwrapData
} from '@duovita/api-client';
import type { CatalogResponse, PurchaseView, SessionInfo, WorldView } from '@duovita/api-client';

/** Central query keys so SignalR events and mutations invalidate the same caches. */
export const queryKeys = {
  session: ['session'] as const,
  catalog: ['catalog'] as const,
  worlds: ['worlds', 'list'] as const,
  world: (worldId: string) => ['worlds', 'detail', worldId] as const,
  purchases: (worldId: string) => ['worlds', worldId, 'purchases'] as const
};

export function useSession() {
  return useQuery({
    queryKey: queryKeys.session,
    queryFn: async ({ signal }) => unwrapData<SessionInfo>(await getApiAuthMe({ signal })),
    staleTime: 60_000
  });
}

export function useCatalog() {
  return useQuery({
    queryKey: queryKeys.catalog,
    queryFn: async ({ signal }) => unwrapData<CatalogResponse>(await getApiCatalog({ signal })),
    staleTime: 5 * 60_000
  });
}

export function useWorlds() {
  return useQuery({
    queryKey: queryKeys.worlds,
    queryFn: async ({ signal }) => unwrapData<WorldView[]>(await getApiWorlds({ signal }))
  });
}

export function useWorld(worldId: string) {
  return useQuery({
    queryKey: queryKeys.world(worldId),
    queryFn: async ({ signal }) => unwrapData<WorldView>(await getApiWorldsWorldId(worldId, { signal })),
    enabled: worldId.length > 0
  });
}

export function usePurchases(worldId: string) {
  return useQuery({
    queryKey: queryKeys.purchases(worldId),
    queryFn: async ({ signal }) =>
      unwrapData<PurchaseView[]>(await getApiWorldsWorldIdPurchases(worldId, { signal })),
    enabled: worldId.length > 0
  });
}

/** Invalidates every cache that a world event can change. */
export function useInvalidateWorld(worldId: string) {
  const queryClient = useQueryClient();
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: queryKeys.world(worldId) }),
      queryClient.invalidateQueries({ queryKey: queryKeys.purchases(worldId) })
    ]);
}
