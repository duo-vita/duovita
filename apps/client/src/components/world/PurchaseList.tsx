import { useTranslation } from 'react-i18next';
import type { CatalogItem, ParticipantView, PurchaseView } from '@duovita/api-client';
import { Badge, Button } from '@duovita/ui';
import { formatDateTime, formatNumber } from '../../lib/format';
import { localizedName, participantName } from '../../lib/localized';

interface PurchaseListProps {
  purchases: PurchaseView[];
  catalog: CatalogItem[];
  /** World participants: used to show localized display names instead of raw user names. */
  participants?: ParticipantView[];
  currentUser: string;
  onConfirm: (purchaseId: string) => void;
  confirmingId: string | null;
}

const STATUS_TONE: Record<string, 'success' | 'brand' | 'neutral' | 'danger'> = {
  confirmed: 'success',
  proposed: 'brand',
  cancelled: 'neutral',
  expired: 'neutral'
};

export function PurchaseList({
  purchases,
  catalog,
  participants = [],
  currentUser,
  onConfirm,
  confirmingId
}: PurchaseListProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;

  function actorName(userName: string): string {
    const participant = participants.find((entry) => entry.userName === userName);
    return participant ? participantName(participant, locale) : userName;
  }

  const currentUserName = actorName(currentUser);

  if (purchases.length === 0) {
    return (
      <p className="rounded-(--radius-md) border border-dashed border-(--color-line) px-4 py-6 text-center text-sm text-(--color-ink-muted)">
        {t('purchases.emptyBody')}
      </p>
    );
  }

  return (
    <ul className="space-y-3">
      {purchases.map((purchase) => {
        const item = catalog.find((entry) => entry.itemId === purchase.itemId);
        const name = item ? localizedName(item, locale) : purchase.itemId;
        const canConfirm = purchase.status === 'proposed' && purchase.proposedBy !== currentUser;
        const isConfirming = confirmingId === purchase.purchaseId;

        return (
          <li
            key={purchase.purchaseId}
            className="rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) p-4"
            data-status={purchase.status}
          >
            <div className="flex flex-wrap items-start justify-between gap-2">
              <div className="min-w-0">
                <p className="text-sm font-semibold text-(--color-ink)">
                  {t('purchases.itemCount', { name, count: purchase.quantity })}
                </p>
                <p className="mt-0.5 text-xs text-(--color-ink-muted)">
                  {t('purchases.total', { amount: formatNumber(purchase.totalCost, locale) })}
                  {purchase.status === 'confirmed' && purchase.confirmedAtUtc
                    ? ` · ${t('purchases.confirmedAt', { date: formatDateTime(purchase.confirmedAtUtc, locale) ?? '' })}`
                    : ''}
                </p>
                <p className="mt-1 text-xs text-(--color-ink-muted)">
                  {purchase.proposedBy === currentUser
                    ? t('purchases.proposedByYou')
                    : t('purchases.proposedBy', { name: actorName(purchase.proposedBy) })}
                  {purchase.status === 'confirmed' && purchase.confirmedBy
                    ? ` · ${t('purchases.confirmedBy', {
                        name: purchase.confirmedBy === currentUser ? currentUserName : actorName(purchase.confirmedBy)
                      })}`
                    : ''}
                </p>
                {purchase.note ? (
                  <p className="mt-2 rounded-(--radius-sm) bg-(--color-surface-muted) px-2 py-1 text-xs text-(--color-ink-muted)">
                    {t('purchases.note')}: {purchase.note}
                  </p>
                ) : null}
              </div>

              <div className="flex shrink-0 flex-col items-end gap-2">
                <Badge tone={STATUS_TONE[purchase.status] ?? 'neutral'}>
                  {t(`purchases.status.${purchase.status}`)}
                </Badge>
                {canConfirm ? (
                  <Button
                    size="sm"
                    onClick={() => onConfirm(purchase.purchaseId)}
                    disabled={isConfirming}
                    aria-label={t('purchases.confirmNamed', { name })}
                  >
                    {isConfirming ? t('purchases.confirming') : t('purchases.confirm')}
                  </Button>
                ) : null}
              </div>
            </div>
          </li>
        );
      })}
    </ul>
  );
}
