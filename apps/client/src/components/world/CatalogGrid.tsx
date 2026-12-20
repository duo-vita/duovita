import { useTranslation } from 'react-i18next';
import type { CatalogItem } from '@duovita/api-client';
import { formatNumber } from '../../lib/format';
import { localizedName } from '../../lib/localized';

interface CatalogGridProps {
  items: CatalogItem[];
  onPropose: (item: CatalogItem) => void;
  disabled?: boolean;
}

export function CatalogGrid({ items, onPropose, disabled = false }: CatalogGridProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;

  return (
    <ul className="grid gap-3 sm:grid-cols-2">
      {items.map((item) => {
        const name = localizedName(item, locale);
        const cost = t('catalog.cost', { amount: formatNumber(item.cost, locale) });
        return (
          <li
            key={item.itemId}
            className="flex items-center justify-between gap-3 rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) p-3"
          >
            <div className="min-w-0">
              <p className="truncate text-sm font-semibold text-(--color-ink)" title={name}>{name}</p>
              <p className="text-xs text-(--color-ink-muted)">{cost}</p>
              <span className="sr-only">{t('catalog.itemLabel', { name, cost: item.cost })}</span>
            </div>
            <button
              type="button"
              onClick={() => onPropose(item)}
              disabled={disabled}
              aria-label={t('catalog.proposeNamed', { name })}
              className="inline-flex h-10 shrink-0 items-center rounded-(--radius-md) bg-(--color-brand) px-3 text-sm font-semibold text-white hover:bg-(--color-brand-hover) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 focus-visible:ring-offset-(--color-canvas) disabled:cursor-not-allowed disabled:opacity-60"
            >
              {t('catalog.propose')}
            </button>
          </li>
        );
      })}
    </ul>
  );
}
