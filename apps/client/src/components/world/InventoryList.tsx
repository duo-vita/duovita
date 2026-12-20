import { useTranslation } from 'react-i18next';
import type { CatalogItem, InventoryItemView } from '@duovita/api-client';
import { localizedName } from '../../lib/localized';

interface InventoryListProps {
  inventory: InventoryItemView[];
  catalog: CatalogItem[];
}

export function InventoryList({ inventory, catalog }: InventoryListProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;

  if (inventory.length === 0) {
    return <p className="text-sm text-(--color-ink-muted)">{t('world.inventoryEmpty')}</p>;
  }

  return (
    <ul className="space-y-1">
      {inventory.map((entry) => {
        const item = catalog.find((candidate) => candidate.itemId === entry.itemId);
        const name = item ? localizedName(item, locale) : entry.itemId;
        return (
          <li key={entry.itemId} className="flex items-center justify-between gap-3 text-sm">
            <span className="truncate text-(--color-ink)">{name}</span>
            <span className="shrink-0 tabular-nums text-(--color-ink-muted)">
              {t('world.inventoryCount', { count: entry.quantity })}
            </span>
          </li>
        );
      })}
    </ul>
  );
}
