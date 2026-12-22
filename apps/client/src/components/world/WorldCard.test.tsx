import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import type { WorldView } from '@duovita/api-client';
import { WorldCard } from './WorldCard';
import { renderWithProviders } from '../../test/render';

function world(overrides: Partial<WorldView>): WorldView {
  return {
    worldId: 'demo-world-1',
    version: 1,
    budget: 1000,
    currency: 'DV',
    participants: [
      { userName: 'alice', displayName: { ru: 'Алиса', en: 'Alice' } },
      { userName: 'bob', displayName: { ru: 'Боб', en: 'Bob' } }
    ],
    inventory: [],
    createdAtUtc: '2026-01-01T00:00:00Z',
    scenarioId: null,
    ...overrides
  };
}

describe('WorldCard', () => {
  it('links a first-home world to the chapter route', async () => {
    await renderWithProviders(
      <WorldCard world={world({ worldId: 'first-home-alice-bob', scenarioId: 'first-home' })} />
    );

    expect(screen.getAllByText(/Наш первый дом/).length).toBeGreaterThan(0);
    const link = screen.getByRole('link');
    expect(link.getAttribute('href')).toBe('/chapters/first-home-alice-bob');
  });

  it('links a world without a scenario to the legacy room route', async () => {
    await renderWithProviders(<WorldCard world={world({})} />);

    expect(screen.getByText('demo-world-1')).toBeDefined();
    const link = screen.getByRole('link');
    expect(link.getAttribute('href')).toBe('/worlds/demo-world-1');
  });
});
