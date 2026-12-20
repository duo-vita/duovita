import { create } from 'zustand';

export const TASK_IDS = ['plant', 'dishes', 'sofa'] as const;
export type TaskId = (typeof TASK_IDS)[number];
export type TaskState = Record<TaskId, boolean>;

export interface PetPosition {
  x: number;
  y: number;
}

export type GameStatus = 'idle' | 'ready' | 'error';

interface GameState {
  tasks: TaskState;
  pet: PetPosition;
  status: GameStatus;
  completedCount: number;
  lastCompleted: TaskId | null;
  completeTask: (id: TaskId) => void;
  resetTasks: () => void;
  setPetPosition: (pet: PetPosition) => void;
  setStatus: (status: GameStatus) => void;
}

export const emptyTasks = (): TaskState => ({ plant: false, dishes: false, sofa: false });

export const useGameStore = create<GameState>()((set) => ({
  tasks: emptyTasks(),
  pet: { x: 0, y: 0 },
  status: 'idle',
  completedCount: 0,
  lastCompleted: null,
  completeTask: (id) =>
    set((state) => {
      if (state.tasks[id]) return state;
      const tasks = { ...state.tasks, [id]: true };
      return {
        tasks,
        completedCount: TASK_IDS.filter((task) => tasks[task]).length,
        lastCompleted: id
      };
    }),
  resetTasks: () => set({ tasks: emptyTasks(), completedCount: 0, lastCompleted: null }),
  setPetPosition: (pet) => set({ pet }),
  setStatus: (status) => set({ status })
}));
