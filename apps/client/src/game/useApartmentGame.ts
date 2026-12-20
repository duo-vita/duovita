import { useEffect, useRef, type RefObject } from 'react';
import type { GameApi, GameBridge } from './types';

export interface ApartmentGameHandle {
  containerRef: RefObject<HTMLDivElement | null>;
  apiRef: RefObject<GameApi | null>;
}

/**
 * Loads Phaser lazily so the game never enters the initial bundle and never runs in jsdom.
 * The bridge is kept in a ref so the scene always sees the latest translator and callbacks.
 */
export function useApartmentGame(bridge: GameBridge): ApartmentGameHandle {
  const containerRef = useRef<HTMLDivElement>(null);
  const apiRef = useRef<GameApi | null>(null);
  const bridgeRef = useRef<GameBridge>(bridge);
  bridgeRef.current = bridge;

  useEffect(() => {
    const element = containerRef.current;
    if (!element) return;

    let cancelled = false;
    let api: GameApi | null = null;

    import('./createGame')
      .then(({ createApartmentGame }) => {
        if (cancelled) return null;
        api = createApartmentGame(element, bridgeRef);
        apiRef.current = api;
        return api;
      })
      .catch(() => {
        bridgeRef.current.onError();
      });

    return () => {
      cancelled = true;
      apiRef.current = null;
      api?.destroy();
    };
  }, []);

  return { containerRef, apiRef };
}
