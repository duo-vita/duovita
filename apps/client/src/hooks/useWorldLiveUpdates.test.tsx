import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { HubConnectionState } from '@microsoft/signalr';
import { createWorldHub, WORLD_EVENT_NAMES, type WorldHub, type WorldHubStatus } from '@duovita/api-client';
import type { SignalRWorldEvent } from '@duovita/api-client';
import { useChapterLiveUpdates, useWorldLiveUpdates } from './useWorldLiveUpdates';
import { queryKeys } from '../api/queries';

vi.mock('@duovita/api-client', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@duovita/api-client')>();
  return { ...actual, createWorldHub: vi.fn() };
});

let eventHandler: ((event: SignalRWorldEvent) => void) | null = null;
let statusHandler: ((status: WorldHubStatus) => void) | null = null;

function installHubMock() {
  eventHandler = null;
  statusHandler = null;
  vi.mocked(createWorldHub).mockReturnValue({
    state: HubConnectionState.Disconnected,
    connect: vi.fn().mockResolvedValue(undefined),
    disconnect: vi.fn().mockResolvedValue(undefined),
    join: vi.fn().mockResolvedValue(undefined),
    onWorldEvent: (handler: (event: SignalRWorldEvent) => void) => {
      eventHandler = handler;
      return () => undefined;
    },
    onStatusChange: (handler: (status: WorldHubStatus) => void) => {
      statusHandler = handler;
      return () => undefined;
    }
  } as unknown as WorldHub);
}

function Probe({ worldId }: { worldId: string | undefined }) {
  useWorldLiveUpdates(worldId);
  return null;
}

function ChapterProbe({ chapterId, version }: { chapterId: string; version: number }) {
  useChapterLiveUpdates(chapterId, version);
  return null;
}

describe('useWorldLiveUpdates', () => {
  afterEach(() => {
    vi.clearAllMocks();
  });

  it('subscribes to chapter invalidation events', () => {
    expect(WORLD_EVENT_NAMES).toContain('chapterChanged');
  });

  it('invalidates the world and purchase caches on a hub event', async () => {
    installHubMock();
    const queryClient = new QueryClient();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');
    render(
      <QueryClientProvider client={queryClient}>
        <Probe worldId="demo-world-1" />
      </QueryClientProvider>
    );

    expect(createWorldHub).toHaveBeenCalled();
    expect(eventHandler).not.toBeNull();

    await act(async () => {
      eventHandler?.({
        type: 'purchaseConfirmed',
        worldId: 'demo-world-1',
        version: 2,
        budget: 760,
        occurredAtUtc: '2026-01-01T10:05:00Z'
      });
    });

    expect(invalidate).toHaveBeenCalledWith({ queryKey: queryKeys.world('demo-world-1') });
    expect(invalidate).toHaveBeenCalledWith({ queryKey: queryKeys.purchases('demo-world-1') });
  });

  it('ignores events for other worlds', async () => {
    installHubMock();
    const queryClient = new QueryClient();
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');
    render(
      <QueryClientProvider client={queryClient}>
        <Probe worldId="demo-world-1" />
      </QueryClientProvider>
    );

    await act(async () => {
      eventHandler?.({
        type: 'worldUpdated',
        worldId: 'another-world',
        version: 2,
        occurredAtUtc: '2026-01-01T10:05:00Z'
      });
    });

    expect(invalidate).not.toHaveBeenCalled();
  });

  it('refetches chapter authority once and ignores stale live versions', async () => {
    installHubMock();
    const queryClient = new QueryClient();
    const refetch = vi.spyOn(queryClient, 'refetchQueries');
    render(
      <QueryClientProvider client={queryClient}>
        <ChapterProbe chapterId="first-home-alice-bob" version={5} />
      </QueryClientProvider>
    );

    await act(async () => {
      eventHandler?.({ type: 'worldUpdated', worldId: 'first-home-alice-bob', version: 4, occurredAtUtc: '2026-01-01T10:05:00Z' });
      eventHandler?.({ type: 'worldUpdated', worldId: 'first-home-alice-bob', version: 6, occurredAtUtc: '2026-01-01T10:06:00Z' });
      eventHandler?.({ type: 'worldUpdated', worldId: 'first-home-alice-bob', version: 6, occurredAtUtc: '2026-01-01T10:06:01Z' });
    });

    expect(refetch).toHaveBeenCalledTimes(1);
    expect(refetch).toHaveBeenCalledWith({ queryKey: queryKeys.chapter('first-home-alice-bob') });
  });

  it('refetches chapter authority when the live connection becomes usable', async () => {
    installHubMock();
    const queryClient = new QueryClient();
    const refetch = vi.spyOn(queryClient, 'refetchQueries');
    render(
      <QueryClientProvider client={queryClient}>
        <ChapterProbe chapterId="first-home-alice-bob" version={5} />
      </QueryClientProvider>
    );

    await act(async () => {
      statusHandler?.('connected');
    });
    expect(refetch).toHaveBeenCalledWith({ queryKey: queryKeys.chapter('first-home-alice-bob') });
  });
});
