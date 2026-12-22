import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { Button } from '@duovita/ui';
import { chapterTranslationKeys } from './types';

interface SafetyMenuProps {
	readonly onPause: () => void;
	readonly onLeaveConfirmed: () => void;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
}

export function SafetyMenu({ onPause, onLeaveConfirmed, isBusy = false, isReadOnly = false }: SafetyMenuProps) {
	const { t } = useTranslation();
	const dialogRef = useRef<HTMLDialogElement>(null);
	const keys = chapterTranslationKeys.safety;

	function confirmLeave(): void {
		dialogRef.current?.close();
		onLeaveConfirmed();
	}

	return (
		<div className="flex min-w-0 flex-wrap gap-2" role="group" aria-label={t(keys.menuLabel)}>
			<Button variant="secondary" onClick={onPause} disabled={isBusy}>
				{t(keys.pause)}
			</Button>
			<Button variant="ghost" onClick={() => dialogRef.current?.showModal()} disabled={isBusy || isReadOnly} className="min-w-0">
				{t(keys.leave)}
			</Button>

			<dialog
				ref={dialogRef}
				aria-labelledby="chapter-leave-title"
				aria-describedby="chapter-leave-description"
				className="w-[calc(100%-2rem)] max-w-md rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-0 text-(--color-ink) shadow-(--shadow-soft) backdrop:bg-black/40"
			>
				<div className="space-y-4 p-5">
					<div>
						<h2 id="chapter-leave-title" className="text-lg font-semibold">
							{t(keys.leaveTitle)}
						</h2>
						<p id="chapter-leave-description" className="mt-2 text-sm text-(--color-ink-muted)">
							{t(keys.leaveBody)}
						</p>
					</div>
					<div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
						<Button variant="secondary" onClick={() => dialogRef.current?.close()}>
							{t(keys.cancel)}
						</Button>
						<Button variant="danger" onClick={confirmLeave} disabled={isBusy || isReadOnly}>
							{t(keys.confirmLeave)}
						</Button>
					</div>
				</div>
			</dialog>
		</div>
	);
}
