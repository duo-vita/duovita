import { useTranslation } from 'react-i18next';
import { Progress } from '@duovita/ui';
import { formatNumber } from '../../lib/format';

interface BudgetMeterProps {
  budget: number;
  /** Visual maximum; the demo world starts at 1000 DV. */
  max?: number;
}

export function BudgetMeter({ budget, max = 1000 }: BudgetMeterProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const low = budget <= max * 0.15;

  return (
    <div>
      <div className="flex items-baseline justify-between gap-3">
        <span className="text-sm font-medium text-(--color-ink-muted)">{t('world.budget')}</span>
        <span className="text-2xl font-bold tabular-nums text-(--color-ink)">
          {t('world.budgetValue', { amount: formatNumber(budget, locale) })}
        </span>
      </div>
      <Progress value={budget} max={max} label={t('a11y.budgetProgress')} className="mt-3" />
      <p className="mt-2 text-xs text-(--color-ink-muted)">{t('world.budgetHint')}</p>
      {low ? (
        <p role="status" className="mt-2 text-xs font-semibold text-(--color-danger-ink)">
          {t('world.budgetLow')}
        </p>
      ) : null}
    </div>
  );
}
