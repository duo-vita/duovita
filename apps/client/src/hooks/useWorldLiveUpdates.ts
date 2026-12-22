import { useEffect, useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { createWorldHub, type WorldHubStatus } from '@duovita/api-client';
import { queryKeys } from '../api/queries';

/**
 * Subscribes to `/hubs/worlds` for one world and invalidates the world/purchase caches on
 * purchaseProposed, purchaseConfirmed and worldUpdated. A failed hub connection degrades to
 * manual refresh instead of breaking the screen.
 */
export function useWorldLiveUpdates(worldId: string | undefined): WorldHubStatus {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<WorldHubStatus>('disconnected');

  useEffect(() => {
    if (!worldId) {
      setStatus('disconnected');
      return;
    }

    const hub = createWorldHub();
    const unsubscribeStatus = hub.onStatusChange(setStatus);
    const unsubscribeEvents = hub.onWorldEvent((event) => {
      if (event.worldId !== worldId) return;
      void queryClient.invalidateQueries({ queryKey: queryKeys.world(worldId) });
      void queryClient.invalidateQueries({ queryKey: queryKeys.purchases(worldId) });
    });

    hub.connect().catch(() => {
      // Live updates are optional: the UI falls back to explicit refresh.
      setStatus('disconnected');
    });

    return () => {
      unsubscribeStatus();
      unsubscribeEvents();
      void hub.disconnect();
    };
  }, [worldId, queryClient]);

  return status;
}

/**
 * Chapter events are private-safe invalidations. The authoritative projection is always refetched;
 * stale or duplicate live versions are ignored so a late event cannot move the UI backwards.
 */
export function useChapterLiveUpdates(chapterId: string | undefined, version: number): WorldHubStatus {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<WorldHubStatus>('disconnected');
  const latestVersion = useRef(version);

  useEffect(() => {
    latestVersion.current = Math.max(latestVersion.current, version);
  }, [version]);

  useEffect(() => {
    if (!chapterId) {
      setStatus('disconnected');
      return;
    }

    const hub = createWorldHub();
    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    const unsubscribeStatus = hub.onStatusChange((nextStatus) => {
      setStatus(nextStatus);
      if (nextStatus !== 'connected') return;
      if (retryTimer) clearTimeout(retryTimer);
      void queryClient.refetchQueries({ queryKey: queryKeys.chapter(chapterId) });
    });
    const unsubscribeEvents = hub.onWorldEvent((event) => {
      if (event.worldId !== chapterId || event.version <= latestVersion.current) return;
      latestVersion.current = event.version;
      void queryClient.refetchQueries({ queryKey: queryKeys.chapter(chapterId) });
    });
    const connect = (): void => {
      void hub.connect().catch(() => {
        setStatus('disconnected');
        retryTimer = setTimeout(connect, 5_000);
      });
    };

    connect();

    return () => {
      if (retryTimer) clearTimeout(retryTimer);
      unsubscribeStatus();
      unsubscribeEvents();
      void hub.disconnect();
    };
  }, [chapterId, queryClient]);

  return status;
}
