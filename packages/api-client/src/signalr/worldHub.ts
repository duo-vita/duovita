import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection
} from '@microsoft/signalr';
import type { SignalRWorldEvent } from '../generated/model';
import { toAbsoluteUrl } from '../http';

export type WorldHubStatus = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';
export type WorldEventHandler = (event: SignalRWorldEvent) => void;
export type StatusHandler = (status: WorldHubStatus) => void;

export const WORLD_HUB_PATH = '/hubs/worlds';
export const WORLD_EVENT_NAMES = ['purchaseProposed', 'purchaseConfirmed', 'worldUpdated', 'chapterChanged'] as const;

export interface WorldHubOptions {
  /** Defaults to `/hubs/worlds` from the approved contract. */
  hubPath?: string;
  /** Optional access token factory for native shells that cannot rely on cookies. */
  accessTokenFactory?: () => string | Promise<string>;
  /**
   * The approved contract documents the server-side group `world:{worldId}` but does not define
   * a client invocation to join it. Leave unset unless the backend publishes a method name.
   */
  joinMethodName?: string;
  logLevel?: LogLevel;
}

export interface WorldHub {
  readonly state: HubConnectionState;
  connect(): Promise<void>;
  disconnect(): Promise<void>;
  /** Joins the world group when `joinMethodName` was provided; otherwise a documented no-op. */
  join(worldId: string): Promise<void>;
  onWorldEvent(handler: WorldEventHandler): () => void;
  onStatusChange(handler: StatusHandler): () => void;
}

export function createWorldHub(options: WorldHubOptions = {}): WorldHub {
  const connection: HubConnection = new HubConnectionBuilder()
    .withUrl(toAbsoluteUrl(options.hubPath ?? WORLD_HUB_PATH), {
      withCredentials: true,
      accessTokenFactory: options.accessTokenFactory
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000])
    .configureLogging(options.logLevel ?? LogLevel.Warning)
    .build();

  const statusHandlers = new Set<StatusHandler>();
  const emitStatus = (status: WorldHubStatus): void => {
    for (const handler of statusHandlers) handler(status);
  };

  connection.onreconnecting(() => emitStatus('reconnecting'));
  connection.onreconnected(() => emitStatus('connected'));
  connection.onclose(() => emitStatus('disconnected'));

  const eventHandlers = new Set<WorldEventHandler>();
  for (const eventName of WORLD_EVENT_NAMES) {
    connection.on(eventName, (payload: SignalRWorldEvent) => {
      for (const handler of eventHandlers) {
        handler(payload);
      }
    });
  }

  return {
    get state() {
      return connection.state;
    },
    async connect() {
      if (connection.state === HubConnectionState.Connected) return;
      emitStatus('connecting');
      await connection.start();
      emitStatus('connected');
    },
    async disconnect() {
      await connection.stop();
      emitStatus('disconnected');
    },
    async join(worldId: string) {
      if (!options.joinMethodName) return;
      await connection.invoke(options.joinMethodName, worldId);
    },
    onWorldEvent(handler: WorldEventHandler) {
      eventHandlers.add(handler);
      return () => eventHandlers.delete(handler);
    },
    onStatusChange(handler: StatusHandler) {
      statusHandlers.add(handler);
      return () => statusHandlers.delete(handler);
    }
  };
}
