import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  getApiAuthMe,
  getApiCatalog,
  getApiChaptersChapterId,
  getApiWorlds,
  getApiWorldsWorldId,
  getApiWorldsWorldIdPurchases,
  unwrapData
} from '@duovita/api-client';
import type { CatalogResponse, ChapterView, PurchaseView, SessionInfo, WorldView } from '@duovita/api-client';
import { markSessionSeen } from '../lib/sessionMarker';

/** Central query keys so SignalR events and mutations invalidate the same caches. */
export const queryKeys = {
  session: ['session'] as const,
  catalog: ['catalog'] as const,
  worlds: ['worlds', 'list'] as const,
  world: (worldId: string) => ['worlds', 'detail', worldId] as const,
  purchases: (worldId: string) => ['worlds', worldId, 'purchases'] as const,
  chapter: (chapterId: string) => ['chapters', 'detail', chapterId] as const
};

export function useSession() {
  return useQuery({
    queryKey: queryKeys.session,
    queryFn: async ({ signal }) => {
      const session = unwrapData<SessionInfo>(await getApiAuthMe({ signal }));
      // Remember per tab that a session really existed, so a later 401 can be reported as an
      // expired session instead of a first-time visit even after a full reload of the page.
      if (session.isAuthenticated) markSessionSeen();
      return session;
    },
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

export function useChapter(chapterId: string) {
  return useQuery({
    queryKey: queryKeys.chapter(chapterId),
    queryFn: async ({ signal }) =>
      unwrapData<ChapterView>(await getApiChaptersChapterId(chapterId, { signal })),
    enabled: chapterId.length > 0,
    retry: false
  });
}

export function useInvalidateChapter(chapterId: string) {
  const queryClient = useQueryClient();
  return () => queryClient.refetchQueries({ queryKey: queryKeys.chapter(chapterId) });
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
