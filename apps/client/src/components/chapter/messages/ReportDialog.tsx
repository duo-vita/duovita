import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, Button } from '@duovita/ui';
import { chapterTranslationKeys } from '../types';
import { communicationErrorKind, REPORT_REASON_IDS, type ChapterReportReason } from '../../../lib/chapterMessages';
import type { ChapterMessageView } from '@duovita/api-client';

interface ReportDialogProps {
	readonly open: boolean;
	/** Message ids pre-selected because the report was opened from a specific message. */
	readonly preselectedMessageIds: readonly string[];
	readonly messages: readonly ChapterMessageView[];
	readonly isPending: boolean;
	readonly error: unknown;
	/** Set once the server acknowledged the report (ChapterReportAckView). */
	readonly ack: { reportId: string } | null;
	readonly onSubmit: (input: { reasonCode: ChapterReportReason; messageIds: readonly string[] }) => void;
	readonly onClose: () => void;
}

const reasonLabelKeys: Record<ChapterReportReason, string> = {
	harassment: chapterTranslationKeys.report.reasonHarassment,
	'sexual-content': chapterTranslationKeys.report.reasonSexualContent,
	'violence-threat': chapterTranslationKeys.report.reasonViolenceThreat,
	doxxing: chapterTranslationKeys.report.reasonDoxxing,
	spam: chapterTranslationKeys.report.reasonSpam,
	other: chapterTranslationKeys.report.reasonOther
};

/**
 * Feature #52 (T014): keyboard-accessible report flow. Native `<dialog>` (like the safety
 * dialogs) with native radios and checkboxes, so keyboard and screen-reader behavior comes from
 * the platform. Copy stays neutral: no blame, no urgency, no consequences promised.
 */
export function ReportDialog({
	open,
	preselectedMessageIds,
	messages,
	isPending,
	error,
	ack,
	onSubmit,
	onClose
}: ReportDialogProps) {
	const { t } = useTranslation();
	const dialogRef = useRef<HTMLDialogElement>(null);
	const keys = chapterTranslationKeys.report;
	const [reason, setReason] = useState<ChapterReportReason | null>(null);
	const [attached, setAttached] = useState<ReadonlySet<string>>(new Set(preselectedMessageIds));

	// Pre-selection from a message context applies when the dialog opens; the user can still change it.
	useEffect(() => {
		if (!open) return;
		setReason(null);
		setAttached(new Set(preselectedMessageIds));
	}, [open, preselectedMessageIds]);

	useEffect(() => {
		const dialog = dialogRef.current;
		if (!dialog) return;
		if (open && !dialog.open) dialog.showModal();
		else if (!open && dialog.open) dialog.close();
	}, [open]);

	const errorMessageKey = useMemo(() => {
		if (!error) return null;
		const kind = communicationErrorKind(error);
		if (kind === 'rate-limited') return keys.errorRateLimited;
		if (kind === 'unavailable') return keys.errorUnavailable;
		return keys.errorGeneric;
	}, [error, keys]);

	const canSubmit = reason !== null && !isPending;

	return (
		<dialog
			ref={dialogRef}
			aria-labelledby="chapter-report-title"
			aria-describedby="chapter-report-description"
			onClose={onClose}
			className="w-[calc(100%-2rem)] max-w-md rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-0 text-(--color-ink) shadow-(--shadow-soft) backdrop:bg-black/40"
		>
			<div className="space-y-4 p-5">
				{ack ? (
					<>
						<div>
							<h2 id="chapter-report-title" className="text-lg font-semibold">
								{t(keys.ackTitle)}
							</h2>
							<p id="chapter-report-description" className="mt-2 text-sm text-(--color-ink-muted)">
								{t(keys.ackBody)}
							</p>
						</div>
						<div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
							<Button onClick={() => dialogRef.current?.close()}>{t(keys.ackClose)}</Button>
						</div>
					</>
				) : (
					<>
						<div>
							<h2 id="chapter-report-title" className="text-lg font-semibold">
								{t(keys.title)}
							</h2>
							<p id="chapter-report-description" className="mt-2 text-sm text-(--color-ink-muted)">
								{t(keys.intro)}
							</p>
						</div>

						<fieldset className="min-w-0" disabled={isPending}>
							<legend className="text-sm font-medium text-(--color-ink)">{t(keys.reasonLabel)}</legend>
							<div className="mt-2 grid gap-2">
								{REPORT_REASON_IDS.map((reasonId) => (
									<label
										key={reasonId}
										className="flex min-h-11 items-center gap-3 rounded-(--radius-md) border border-(--color-line) px-3 py-2 text-sm text-(--color-ink) focus-within:outline-none focus-within:ring-2 focus-within:ring-(--color-focus)"
									>
										<input
											type="radio"
											name="chapter-report-reason"
											value={reasonId}
											checked={reason === reasonId}
											onChange={() => setReason(reasonId)}
											className="size-5 accent-(--color-brand)"
										/>
										<span className="min-w-0 break-words">{t(reasonLabelKeys[reasonId])}</span>
									</label>
								))}
							</div>
						</fieldset>

						{messages.length > 0 ? (
							<fieldset className="min-w-0" disabled={isPending}>
								<legend className="text-sm font-medium text-(--color-ink)">{t(keys.messagesLabel)}</legend>
								<div className="mt-2 grid gap-2">
									{messages.map((message) => (
										<label
											key={message.messageId}
											className="flex min-h-11 items-center gap-3 rounded-(--radius-md) border border-(--color-line) px-3 py-2 text-sm text-(--color-ink) focus-within:outline-none focus-within:ring-2 focus-within:ring-(--color-focus)"
										>
											<input
												type="checkbox"
												checked={attached.has(message.messageId)}
												onChange={(event) => {
													const next = new Set(attached);
													if (event.target.checked) next.add(message.messageId);
													else next.delete(message.messageId);
													setAttached(next);
												}}
												className="size-5 accent-(--color-brand)"
											/>
											<span className="min-w-0 break-words">{t(keys.messageRef, { seq: message.seq })}</span>
										</label>
									))}
								</div>
							</fieldset>
						) : null}

						{errorMessageKey ? (
							<Alert tone="danger" role="alert">
								<AlertDescription>{t(errorMessageKey)}</AlertDescription>
							</Alert>
						) : null}

						<div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
							<Button variant="secondary" onClick={() => dialogRef.current?.close()} disabled={isPending}>
								{t(keys.cancel)}
							</Button>
							<Button
								onClick={() => reason && onSubmit({ reasonCode: reason, messageIds: [...attached] })}
								disabled={!canSubmit}
							>
								{isPending ? t(keys.submitting) : t(keys.submit)}
							</Button>
						</div>
					</>
				)}
			</div>
		</dialog>
	);
}
