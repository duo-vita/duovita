import type { TaskId } from '../stores/gameStore';

export type Direction = 'up' | 'down' | 'left' | 'right';

/** Messages the React layer receives from the Phaser scene. */
export interface GameBridge {
  translate: (key: string, options?: Record<string, unknown>) => string;
  onTaskCompleted: (id: TaskId) => void;
  onPetMoved: (x: number, y: number) => void;
  onReady: () => void;
  onError: () => void;
  reducedMotion: boolean;
  mode?: 'world' | 'chapter';
  chapterInventory?: readonly string[];
}

export interface GameApi {
  move(direction: Direction): void;
  interact(): void;
  destroy(): void;
}
