import { beforeEach, describe, expect, it } from 'vitest';
import { TASK_IDS, useGameStore } from './gameStore';

describe('game store', () => {
  beforeEach(() => {
    useGameStore.getState().resetTasks();
    useGameStore.setState({ pet: { x: 0, y: 0 }, status: 'idle' });
  });

  it('completes each task once and counts it', () => {
    const { completeTask } = useGameStore.getState();
    completeTask('plant');
    completeTask('plant');
    completeTask('dishes');
    const state = useGameStore.getState();
    expect(state.tasks.plant).toBe(true);
    expect(state.tasks.dishes).toBe(true);
    expect(state.tasks.sofa).toBe(false);
    expect(state.completedCount).toBe(2);
    expect(state.lastCompleted).toBe('dishes');
  });

  it('tracks pet position and scene status', () => {
    useGameStore.getState().setPetPosition({ x: 120, y: 280 });
    useGameStore.getState().setStatus('ready');
    const state = useGameStore.getState();
    expect(state.pet).toEqual({ x: 120, y: 280 });
    expect(state.status).toBe('ready');
    expect(TASK_IDS).toHaveLength(3);
  });
});
