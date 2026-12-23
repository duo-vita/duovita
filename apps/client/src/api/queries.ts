import { useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import {
  getApiAuthMe,
  getApiCatalog,
  getApiChaptersChapterId,
  getApiChaptersChapterIdMessages,
  getApiProgress,
  getApiReminders,
  getApiRemindersSettings,
  getApiWorlds,
  getApiWorldsWorldId,
  getApiWorldsWorldIdPurchases,
  unwrapData
} from '@duovita/api-client';
import type {
  ChapterMessagesView,
  ChapterView,
  CatalogResponse,
  ProgressView,
  PurchaseView,
  ReminderItemView,
  ReminderSettingsView,
  SessionInfo,
  WorldView
} from '@duovita/api-client';
import {
  MAX_MESSAGE_HISTORY_PAGES,
  MESSAGE_PAGE_SIZE,
  orderAndDedupeMessages,
  type ChapterMessagesCache
} from '../lib/chapterMessages';
import { markSessionSeen } from '../lib/sessionMarker';
import { isApiError } from '@duovita/api-client';

/** Central query keys so SignalR events and mutations invalidate the same caches. */
export const queryKeys = {
  session: ['session'] as const,
  catalog: ['catalog'] as const,
  worlds: ['worlds', 'list'] as const,
  world: (worldId: string) => ['worlds', 'detail', worldId] as const,
  purchases: (worldId: string) => ['worlds', worldId, 'purchases'] as const,
  chapter: (chapterId: string) => ['chapters', 'detail', chapterId] as const,
  chapterMessages: (chapterId: string) => ['chapters', chapterId, 'messages'] as const,
  progress: ['progress'] as const,
  reminderSettings: ['reminders', 'settings'] as const,
  reminders: ['reminders', 'items'] as const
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

/**
 * Feature #52: server-authoritative message history (FR-104). The server pages forward by
 * `afterSeq` in ascending sequence order, so reconstruction walks from seq 0 until `latestSeq`
 * is covered. A defensive page bound keeps the loop finite for very long histories; the panel
 * then offers "load more", which continues the same afterSeq paging.
 */
export function useChapterMessages(chapterId: string) {
  return useQuery({
    queryKey: queryKeys.chapterMessages(chapterId),
    queryFn: async ({ signal }): Promise<ChapterMessagesCache> => {
      let collected: ChapterMessagesView['messages'] = [];
      let latestSeq = 0;
      let cursor = 0;
      for (let page = 0; page < MAX_MESSAGE_HISTORY_PAGES; page += 1) {
        const view = unwrapData<ChapterMessagesView>(
          await getApiChaptersChapterIdMessages(
            chapterId,
            { afterSeq: cursor, take: MESSAGE_PAGE_SIZE },
            { signal }
          )
        );
        latestSeq = Math.max(latestSeq, view.latestSeq);
        collected = [...collected, ...view.messages];
        const lastSeq = view.messages.at(-1)?.seq;
        if (lastSeq === undefined || lastSeq <= cursor || lastSeq >= latestSeq) break;
        cursor = lastSeq;
      }
      const messages = orderAndDedupeMessages(collected);
      const complete = messages.length === 0 || (messages.at(-1)?.seq ?? 0) >= latestSeq;
      return { messages, latestSeq, complete };
    },
    enabled: chapterId.length > 0,
    retry: false
  });
}

/** Fetches the next page after `afterSeq` and merges it into the cached history. */
export async function loadOlderChapterMessages(
  chapterId: string,
  queryClient: QueryClient,
  current: ChapterMessagesCache
): Promise<ChapterMessagesCache> {
  const cursor = current.messages.at(-1)?.seq ?? 0;
  const view = unwrapData<ChapterMessagesView>(
    await getApiChaptersChapterIdMessages(chapterId, { afterSeq: cursor, take: MESSAGE_PAGE_SIZE })
  );
  const messages = orderAndDedupeMessages([...current.messages, ...view.messages]);
  const complete = messages.length === 0 || (messages.at(-1)?.seq ?? 0) >= Math.max(current.latestSeq, view.latestSeq);
  const next = { messages, latestSeq: Math.max(current.latestSeq, view.latestSeq), complete };
  queryClient.setQueryData(queryKeys.chapterMessages(chapterId), next);
  return next;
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

/**
 * Feature #53: authoritative pair progression (FR-201). A 404 means the caller has no live
 * pair chapter (outsider, exited or no pair yet) — that is a normal "nothing to show" state,
 * not an error, so the query resolves to null instead of surfacing an error banner.
 */
export function useProgress() {
  return useQuery({
    queryKey: queryKeys.progress,
    queryFn: async ({ signal }): Promise<ProgressView | null> => {
      try {
        return unwrapData<ProgressView>(await getApiProgress({ signal }));
      } catch (error) {
        if (isApiError(error) && error.status === 404) return null;
        throw error;
      }
    },
    retry: false,
    staleTime: 30_000
  });
}

/** Feature #53: the caller's reminder settings (opt-in default off — FR-204). */
export function useReminderSettings() {
  return useQuery({
    queryKey: queryKeys.reminderSettings,
    queryFn: async ({ signal }) =>
      unwrapData<ReminderSettingsView>(await getApiRemindersSettings({ signal })),
    staleTime: 30_000
  });
}

/** Feature #53: persisted in-app reminder deliveries (FR-210). */
export function useReminders() {
  return useQuery({
    queryKey: queryKeys.reminders,
    queryFn: async ({ signal }) =>
      unwrapData<ReminderItemView[]>(await getApiReminders({ signal })),
    staleTime: 30_000
  });
}

/** Refetches the authoritative progression read (used by the live signal listener). */
export function useInvalidateProgress() {
  const queryClient = useQueryClient();
  return () =>
    Promise.all([
      queryClient.refetchQueries({ queryKey: queryKeys.progress }),
      queryClient.refetchQueries({ queryKey: queryKeys.reminders })
    ]);
}
