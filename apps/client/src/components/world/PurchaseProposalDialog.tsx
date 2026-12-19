import { useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import * as Dialog from '@radix-ui/react-dialog';
import type { CatalogItem } from '@duovita/api-client';
import { Button, Input, Label } from '@duovita/ui';
import { localizedName } from '../../lib/localized';

export interface ProposalSubmitValue {
  quantity: number;
  note: string;
}

interface PurchaseProposalDialogProps {
  item: CatalogItem | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSubmit: (value: ProposalSubmitValue) => void;
  pending: boolean;
  error?: string | null;
}

const DEFAULT_QUANTITY = 1;

export function PurchaseProposalDialog({
  item,
  open,
  onOpenChange,
  onSubmit,
  pending,
  error
}: PurchaseProposalDialogProps) {
  const { t, i18n } = useTranslation();
  const locale = i18n.language;
  const [quantity, setQuantity] = useState(DEFAULT_QUANTITY);
  const [note, setNote] = useState('');
  const previouslyFocused = useRef<HTMLElement | null>(null);

  const validQuantity = Number.isInteger(quantity) && quantity >= 1 && quantity <= 10;

  function handleOpenChange(openState: boolean) {
    if (!openState) {
      setQuantity(DEFAULT_QUANTITY);
      setNote('');
    }
    onOpenChange(openState);
  }

  // Capture the trigger before Radix's (passive) focus scope moves focus into the dialog,
  // so closing can return focus to the control that opened it instead of dropping to <body>.
  useLayoutEffect(() => {
    if (open) previouslyFocused.current = document.activeElement as HTMLElement | null;
  }, [open]);

  return (
    <Dialog.Root open={open} onOpenChange={handleOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-black/40" />
        <Dialog.Content
          className="fixed left-1/2 top-1/2 z-50 max-h-[calc(100dvh-2rem)] w-[min(92vw,32rem)] -translate-x-1/2 -translate-y-1/2 overflow-y-auto rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-6 shadow-(--shadow-soft) focus:outline-none"
          aria-describedby="proposal-description"
          aria-modal="true"
          onCloseAutoFocus={(event) => {
            // Restore focus to the button that opened the dialog instead of dropping to <body>.
            event.preventDefault();
            previouslyFocused.current?.focus();
          }}
        >
          <Dialog.Title className="text-lg font-semibold text-(--color-ink)">
            {t('catalog.dialogTitle')}
          </Dialog.Title>
          <Dialog.Description id="proposal-description" className="mt-1 text-sm text-(--color-ink-muted)">
            {t('catalog.dialogBody')}
          </Dialog.Description>

          {item ? (
            <p className="mt-4 rounded-(--radius-md) bg-(--color-surface-muted) px-3 py-2 text-sm font-medium text-(--color-ink)">
              {localizedName(item, locale)}
            </p>
          ) : null}

          <form
            className="mt-4 space-y-4"
            onSubmit={(event) => {
              event.preventDefault();
              if (!validQuantity || pending) return;
              onSubmit({ quantity, note: note.trim() });
            }}
          >
            <div>
              <Label htmlFor="proposal-quantity">{t('catalog.quantity')}</Label>
              <Input
                id="proposal-quantity"
                type="number"
                inputMode="numeric"
                min={1}
                max={10}
                step={1}
                value={quantity}
                onChange={(event) => setQuantity(Number(event.target.value))}
                aria-invalid={!validQuantity}
                required
              />
              {!validQuantity ? (
                <p role="alert" className="mt-1 text-xs font-medium text-(--color-danger-ink)">
                  {t('errors.badRequest')}
                </p>
              ) : null}
            </div>

            <div>
              <Label htmlFor="proposal-note">{t('catalog.noteLabel')}</Label>
              <textarea
                id="proposal-note"
                maxLength={280}
                rows={2}
                value={note}
                onChange={(event) => setNote(event.target.value)}
                placeholder={t('catalog.notePlaceholder')}
                className="w-full rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 py-2 text-sm text-(--color-ink) placeholder:text-(--color-ink-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2 focus-visible:ring-offset-(--color-canvas)"
              />
            </div>

            {error ? (
              <p role="alert" className="text-sm font-medium text-(--color-danger-ink)">
                {error}
              </p>
            ) : null}

            <div className="flex justify-end gap-2">
              <Dialog.Close asChild>
                <Button type="button" variant="secondary" disabled={pending}>
                  {t('catalog.cancel')}
                </Button>
              </Dialog.Close>
              <Button type="submit" disabled={!validQuantity || pending}>
                {pending ? t('catalog.proposing') : t('catalog.submit')}
              </Button>
            </div>
          </form>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}