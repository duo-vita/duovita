import { useEffect, useState } from 'react';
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
