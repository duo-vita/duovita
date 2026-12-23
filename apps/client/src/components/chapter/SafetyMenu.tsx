import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { Button } from '@duovita/ui';
import { chapterTranslationKeys } from './types';

interface SafetyMenuProps {
	readonly onPause: () => void;
	readonly onLeaveConfirmed: () => void;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
	/** Feature #52: block is offered while the chapter is active (terminal contact prevention). */
	readonly canBlock?: boolean;
	readonly onBlockConfirmed?: () => void;
}

export function SafetyMenu({
	onPause,
	onLeaveConfirmed,
	isBusy = false,
	isReadOnly = false,
	canBlock = false,
	onBlockConfirmed
}: SafetyMenuProps) {
	const { t } = useTranslation();
	const leaveDialogRef = useRef<HTMLDialogElement>(null);
	const blockDialogRef = useRef<HTMLDialogElement>(null);
	const keys = chapterTranslationKeys.safety;

	function confirmLeave(): void {
		leaveDialogRef.current?.close();
		onLeaveConfirmed();
	}

	function confirmBlock(): void {
		blockDialogRef.current?.close();
		onBlockConfirmed?.();
	}

	return (
		<div className="flex min-w-0 flex-wrap gap-2" role="group" aria-label={t(keys.menuLabel)}>
			<Button variant="secondary" onClick={onPause} disabled={isBusy}>
				{t(keys.pause)}
			</Button>
			<Button variant="ghost" onClick={() => leaveDialogRef.current?.showModal()} disabled={isBusy || isReadOnly} className="min-w-0">
				{t(keys.leave)}
			</Button>
			{canBlock && onBlockConfirmed ? (
				<Button
					variant="ghost"
					onClick={() => blockDialogRef.current?.showModal()}
					disabled={isBusy || isReadOnly}
					className="min-w-0"
				>
					{t(keys.block)}
				</Button>
			) : null}

			<dialog
				ref={leaveDialogRef}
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
						<Button variant="secondary" onClick={() => leaveDialogRef.current?.close()}>
							{t(keys.cancel)}
						</Button>
						<Button variant="danger" onClick={confirmLeave} disabled={isBusy || isReadOnly}>
							{t(keys.confirmLeave)}
						</Button>
					</div>
				</div>
			</dialog>

			<dialog
				ref={blockDialogRef}
				aria-labelledby="chapter-block-title"
				aria-describedby="chapter-block-description"
				className="w-[calc(100%-2rem)] max-w-md rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-0 text-(--color-ink) shadow-(--shadow-soft) backdrop:bg-black/40"
			>
				<div className="space-y-4 p-5">
					<div>
						<h2 id="chapter-block-title" className="text-lg font-semibold">
							{t(keys.blockTitle)}
						</h2>
						<p id="chapter-block-description" className="mt-2 text-sm text-(--color-ink-muted)">
							{t(keys.blockBody)}
						</p>
					</div>
					<div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
						<Button variant="secondary" onClick={() => blockDialogRef.current?.close()}>
							{t(keys.cancel)}
						</Button>
						<Button variant="danger" onClick={confirmBlock} disabled={isBusy || isReadOnly}>
							{t(keys.confirmBlock)}
						</Button>
					</div>
				</div>
			</dialog>
		</div>
	);
}
