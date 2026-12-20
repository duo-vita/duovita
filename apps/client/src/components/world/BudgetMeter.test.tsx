import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { BudgetMeter } from './BudgetMeter';
import { renderWithProviders } from '../../test/render';

describe('BudgetMeter', () => {
  it('renders the remaining budget with progress semantics', async () => {
    await renderWithProviders(<BudgetMeter budget={1000} />);
    expect(screen.getByText(/1\s000\sDV/)).toBeInTheDocument();
    const progress = screen.getByRole('progressbar', { name: 'Остаток общего бюджета' });
    expect(progress).toHaveAttribute('aria-valuenow', '1000');
    expect(progress).toHaveAttribute('aria-valuemax', '1000');
    expect(screen.getByText('Общий бюджет пары. Списание происходит только после подтверждения покупки партнёром.')).toBeInTheDocument();
  });

  it('warns when the budget is almost exhausted', async () => {
    await renderWithProviders(<BudgetMeter budget={100} />);
    expect(screen.getByRole('status')).toHaveTextContent('Бюджет почти закончился');
  });

  it('localizes the label when the locale is English', async () => {
    await renderWithProviders(<BudgetMeter budget={420} />, { locale: 'en' });
    expect(screen.getByText('Shared budget')).toBeInTheDocument();
    expect(screen.getByText(/420\sDV/)).toBeInTheDocument();
  });
});
