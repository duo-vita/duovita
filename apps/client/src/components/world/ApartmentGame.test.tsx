import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApartmentGame } from './ApartmentGame';
import { renderWithProviders } from '../../test/render';
import { useGameStore } from '../../stores/gameStore';

vi.mock('../../game/useApartmentGame', () => ({
  useApartmentGame: () => ({ containerRef: { current: null }, apiRef: { current: null } })
}));

describe('ApartmentGame', () => {
  it('renders scene controls and an accessible task list', async () => {
    await renderWithProviders(<ApartmentGame />);
    expect(screen.getByRole('application', { name: /2D-сцена квартиры/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Вверх' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Взаимодействовать' })).toBeInTheDocument();
    expect(screen.getByText('Полить растение')).toBeInTheDocument();
    expect(screen.getByText('Помыть посуду')).toBeInTheDocument();
    expect(screen.getByText('Разобрать диван')).toBeInTheDocument();
  });

  it('completes a task from the accessible list and announces it', async () => {
    const user = userEvent.setup();
    useGameStore.getState().resetTasks();
    await renderWithProviders(<ApartmentGame />);

    const buttons = screen.getAllByRole('button', { name: /^Отметить дело: / });
    expect(buttons.map((button) => button.getAttribute('aria-label'))).toEqual([
      'Отметить дело: Полить растение',
      'Отметить дело: Помыть посуду',
      'Отметить дело: Разобрать диван'
    ]);
    await user.click(screen.getByRole('button', { name: 'Отметить дело: Полить растение' }));

    expect(useGameStore.getState().tasks.plant).toBe(true);
    expect(useGameStore.getState().completedCount).toBe(1);
    expect(screen.getByText('Выполнено 1 из 3')).toBeInTheDocument();
    expect(screen.getByText('Дело выполнено: Полить растение')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: /^Отметить дело: / })).toHaveLength(2);
  });
});
