import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, Badge, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { isApiError } from '@duovita/api-client';
import { useQueryClient } from '@tanstack/react-query';
import { useChapterMessages, loadOlderChapterMessages } from '../../../api/queries';
import { useFileChapterReport, useSendChapterMessage } from '../../../api/mutations';
import { useChapterMessageSignals } from '../../../hooks/useChapterMessageSignals';
import {
	canSendChapterMessage,
	communicationErrorKind,
	MAX_MESSAGE_LENGTH,
	formatMessageTimestamp
} from '../../../lib/chapterMessages';
import { chapterTranslationKeys, type ChapterLocale } from '../types';
import { ReportDialog } from './ReportDialog';

export interface ChapterMessageParticipant {
	readonly name: string;
	readonly isSelf: boolean;
}

interface ChapterMessagesPanelProps {
	readonly chapterId: string;
	readonly locale: ChapterLocale;
	/** Display names by sender user name plus self flag for neutral attribution. */
	readonly participantsByUserName: Readonly<Record<string, ChapterMessageParticipant>>;
	/** Authoritative chapter version: a change triggers a reconciling history refetch. */
	readonly chapterVersion: number;
	/** Disables the composer while offline, paused, or reconnecting. */
	readonly isReadOnly: boolean;
	readonly isBusy?: boolean;
}

/**
 * Feature #52 (T013/T015): chapter message list + composer. Ordering, filtering and limits are
 * server-authoritative (constitution §II); this panel renders the authorized history, sends
 * through the idempotent contract client, and stays neutral in every state — no blame, no
 * urgency, no read receipts or presence cues (FR-113, FR-114).
 */
export function ChapterMessagesPanel({
	chapterId,
	locale,
	participantsByUserName,
	chapterVersion,
	isReadOnly,
	isBusy = false
}: ChapterMessagesPanelProps) {
	const { t } = useTranslation();
	const queryClient = useQueryClient();
	const keys = chapterTranslationKeys.messages;
	const reportKeys = chapterTranslationKeys.report;
	const history = useChapterMessages(chapterId);
	const send = useSendChapterMessage(chapterId);
	const report = useFileChapterReport(chapterId);
	const [draft, setDraft] = useState('');
	const [reportOpen, setReportOpen] = useState(false);
	const [preselectedMessageIds, setPreselectedMessageIds] = useState<readonly string[]>([]);
	const composerRef = useRef<HTMLTextAreaElement>(null);
	useChapterMessageSignals(chapterId);

	// A chapter change (stage, partner action, explicit refresh) reconciles the private history
	// with the server; SignalR invalidation-only events cover the live path.
	const lastSeenVersion = useRef(chapterVersion);
	useEffect(() => {
		if (chapterVersion === lastSeenVersion.current) return;
		lastSeenVersion.current = chapterVersion;
		if (chapterVersion > 0) void history.refetch();
	}, [chapterVersion, history]);

	const messages = history.data?.messages ?? [];
	const historyCache = history.data;
	const canLoadOlder = historyCache ? !historyCache.complete : false;
	const sendDisabled = isReadOnly || isBusy || send.isPending || !canSendChapterMessage(draft);
	const trimmedDraft = draft.trim();

	const sendErrorKind = send.error ? communicationErrorKind(send.error) : null;
	const sendErrorKey = sendErrorKind === 'validation'
		? keys.errorValidation
		: sendErrorKind === 'rate-limited'
			? keys.errorRateLimited
			: sendErrorKind === 'generic' || sendErrorKind === 'unavailable'
				? keys.errorGeneric
				: null;

	// Contact prevention and terminal chapters end messaging: neutral state, no composer (FR-105).
	const messagingForbidden = isApiError(history.error) && history.error.status === 403;

	function openReport(messageIds: readonly string[]): void {
		setPreselectedMessageIds(messageIds);
		report.reset();
		setReportOpen(true);
	}

	function submitMessage(): void {
		if (!canSendChapterMessage(draft)) return;
		send.mutate(trimmedDraft, {
			onSuccess: () => {
				setDraft('');
				composerRef.current?.focus();
			}
		});
	}

	return (
		<Card id="chapter-messages">
			<div className="flex flex-wrap items-start justify-between gap-2">
				<div>
					<CardTitle>{t(keys.title)}</CardTitle>
					<CardDescription>{t(keys.privacy)}</CardDescription>
				</div>
				<div className="flex min-w-0 flex-wrap gap-2">
					<Button variant="secondary" onClick={() => void history.refetch()} disabled={isBusy}>
						{t(keys.refresh)}
					</Button>
					<Button
						variant="ghost"
						onClick={() => openReport([])}
						disabled={isBusy || messagingForbidden}
						className="min-w-0"
					>
						{t(reportKeys.openFromPanel)}
					</Button>
				</div>
			</div>

			{messagingForbidden ? (
				<Alert tone="info" role="status" className="mt-4">
					<AlertDescription>{t(keys.unavailable)}</AlertDescription>
				</Alert>
			) : history.isError ? (
				<Alert tone="danger" role="alert" className="mt-4">
					<AlertDescription>{t(keys.errorGeneric)}</AlertDescription>
					<div className="mt-3">
						<Button variant="secondary" onClick={() => void history.refetch()}>
							{t(keys.refresh)}
						</Button>
					</div>
				</Alert>
			) : (
				<>
					<section aria-label={t(keys.listLabel)} className="mt-4">
						{history.isPending ? (
							<p className="text-sm text-(--color-ink-muted)" role="status">
								{t(keys.loading)}
							</p>
						) : messages.length === 0 ? (
							<p className="text-sm text-(--color-ink-muted)">{t(keys.empty)}</p>
						) : (
							<ol className="grid max-h-96 gap-2 overflow-y-auto" aria-live="polite">
								{messages.map((message) => {
									const participant = participantsByUserName[message.senderUserName];
									const senderName = participant?.name ?? message.senderUserName;
									const time = formatMessageTimestamp(message.createdAtUtc, locale);
									return (
										<li
											key={message.messageId}
											data-seq={message.seq}
											className="min-w-0 rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) p-3"
										>
											<div className="flex flex-wrap items-baseline justify-between gap-2">
												<p className="min-w-0 text-sm font-medium break-words text-(--color-ink)">
													{t(keys.messageFrom, { sender: senderName, time })}
													{participant?.isSelf ? (
														<>
															{' '}
															<Badge tone="brand">{t('chapter.you')}</Badge>
														</>
													) : null}
												</p>
												<Button
													variant="ghost"
													className="min-h-11 px-3 text-xs"
													aria-label={t(keys.reportMessage, { sender: senderName })}
													onClick={() => openReport([message.messageId])}
													disabled={isBusy || messagingForbidden}
												>
													{t(reportKeys.openFromPanel)}
												</Button>
											</div>
											<p className="mt-1 min-w-0 whitespace-pre-wrap break-words text-(--color-ink)">
												{message.body}
											</p>
										</li>
									);
								})}
							</ol>
						)}
						{canLoadOlder ? (
							<div className="mt-2">
								<Button
									variant="secondary"
									onClick={() => {
										if (historyCache) void loadOlderChapterMessages(chapterId, queryClient, historyCache);
									}}
									disabled={history.isFetching}
								>
									{t(keys.loadOlder)}
								</Button>
							</div>
						) : null}
					</section>

					<form
						className="mt-4 grid gap-2"
						onSubmit={(event) => {
							event.preventDefault();
							submitMessage();
						}}
					>
						<label htmlFor="chapter-message-input" className="text-sm font-medium text-(--color-ink)">
							{t(keys.composerLabel)}
						</label>
						<textarea
							id="chapter-message-input"
							ref={composerRef}
							value={draft}
							onChange={(event) => setDraft(event.target.value)}
							placeholder={t(keys.composerPlaceholder)}
							rows={2}
							disabled={isReadOnly || isBusy}
							className="min-h-11 w-full rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) p-2 text-(--color-ink) placeholder:text-(--color-ink-muted) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:cursor-not-allowed disabled:opacity-60"
						/>
						<div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
							<p
								aria-live="polite"
								className={
									draft.length > MAX_MESSAGE_LENGTH
										? 'text-sm font-medium text-(--color-danger)'
										: 'text-sm text-(--color-ink-muted)'
								}
							>
								{draft.length > MAX_MESSAGE_LENGTH
									? t(keys.counterOverLimit, { count: draft.length, maximum: MAX_MESSAGE_LENGTH })
									: t(keys.counter, { count: draft.length, maximum: MAX_MESSAGE_LENGTH })}
							</p>
							<Button type="submit" className="w-full sm:w-auto" disabled={sendDisabled}>
								{send.isPending ? t(keys.sending) : t(keys.send)}
							</Button>
						</div>
						{sendErrorKey ? (
							<Alert tone="danger" role="alert">
								<AlertDescription>{t(sendErrorKey)}</AlertDescription>
							</Alert>
						) : null}
					</form>
				</>
			)}

			<ReportDialog
				open={reportOpen}
				preselectedMessageIds={preselectedMessageIds}
				messages={messages}
				isPending={report.isPending}
				error={report.error}
				ack={report.data ? { reportId: report.data.reportId } : null}
				onSubmit={(input) => report.mutate(input)}
				onClose={() => setReportOpen(false)}
			/>
		</Card>
	);
}
