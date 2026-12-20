import { describe, expect, it, vi } from 'vitest';
import { fireEvent, screen } from '@testing-library/react';
import { CATALOG } from '@duovita/api-client/testing';
import type { PurchaseView } from '@duovita/api-client';
import { PurchaseList } from './PurchaseList';
import { renderWithProviders } from '../../test/render';

function purchase(overrides: Partial<PurchaseView>): PurchaseView {
  return {
    purchaseId: '00000000-0000-4000-8000-000000000001',
    worldId: 'demo-world-1',
    itemId: 'flowers',
    quantity: 1,
    unitCost: 120,
    totalCost: 120,
    status: 'proposed',
    proposedBy: 'bob',
    confirmedBy: null,
    note: null,
    createdAtUtc: '2026-01-01T10:00:00Z',
    confirmedAtUtc: null,
    version: 1,
    ...overrides
  };
}

describe('PurchaseList', () => {
  it('offers confirmation only for the partner proposal', async () => {
    const onConfirm = vi.fn();
    await renderWithProviders(
      <PurchaseList
        purchases={[
          purchase({ purchaseId: 'p-1', proposedBy: 'bob' }),
          purchase({
            purchaseId: 'p-2',
            proposedBy: 'alice',
            status: 'confirmed',
            confirmedBy: 'bob',
            confirmedAtUtc: '2026-01-01T10:05:00Z'
          })
        ]}
        catalog={CATALOG}
        currentUser="alice"
        onConfirm={onConfirm}
        confirmingId={null}
      />
    );

    const confirmButtons = screen.getAllByRole('button', { name: /^Подтвердить покупку/ });
    expect(confirmButtons).toHaveLength(1);
    expect(confirmButtons[0]).toHaveAccessibleName('Подтвердить покупку: Цветы');
    fireEvent.click(confirmButtons[0]!);
    expect(onConfirm).toHaveBeenCalledWith('p-1');

    expect(screen.getByText('Подтверждено')).toBeInTheDocument();
    expect(screen.getByText(/Вы предложили/)).toBeInTheDocument();
    // Without participant views the raw user name is the fallback.
    expect(screen.getByText(/Предложил\(а\) bob/)).toBeInTheDocument();
  });

  it('gives every confirm button a unique accessible name and shows localized participant names', async () => {
    const onConfirm = vi.fn();
    await renderWithProviders(
      <PurchaseList
        purchases={[
          purchase({ purchaseId: 'p-1', itemId: 'flowers', proposedBy: 'bob' }),
          purchase({
            purchaseId: 'p-2',
            itemId: 'groceries',
            quantity: 2,
            unitCost: 80,
            totalCost: 160,
            proposedBy: 'bob'
          })
        ]}
        catalog={CATALOG}
        participants={[
          { userName: 'alice', displayName: { ru: 'Алиса', en: 'Alice' } },
          { userName: 'bob', displayName: { ru: 'Боб', en: 'Bob' } }
        ]}
        currentUser="alice"
        onConfirm={onConfirm}
        confirmingId={null}
      />
    );

    expect(screen.getByRole('button', { name: 'Подтвердить покупку: Цветы' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Подтвердить покупку: Продукты' })).toBeInTheDocument();
    expect(screen.getAllByText('Предложил(а) Боб')).toHaveLength(2);
    expect(screen.queryByText(/Предложил\(а\) bob/)).toBeNull();
  });

  it('disables the button while that purchase is confirming', async () => {
    await renderWithProviders(
      <PurchaseList
        purchases={[purchase({ proposedBy: 'bob' })]}
        catalog={CATALOG}
        currentUser="alice"
        onConfirm={vi.fn()}
        confirmingId="00000000-0000-4000-8000-000000000001"
      />
    );
    expect(screen.getByRole('button', { name: 'Подтвердить покупку: Цветы' })).toBeDisabled();
  });

  it('shows an empty state', async () => {
    await renderWithProviders(
      <PurchaseList purchases={[]} catalog={CATALOG} currentUser="alice" onConfirm={vi.fn()} confirmingId={null} />
    );
    expect(screen.getByText('Предложите первую покупку из каталога.')).toBeInTheDocument();
  });

  it('localizes statuses', async () => {
    await renderWithProviders(
      <PurchaseList
        purchases={[purchase({ status: 'cancelled', proposedBy: 'alice' })]}
        catalog={CATALOG}
        currentUser="alice"
        onConfirm={vi.fn()}
        confirmingId={null}
      />,
      { locale: 'en' }
    );
    expect(screen.getByText('Cancelled')).toBeInTheDocument();
  });
});
