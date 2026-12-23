import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isApiError, type AdminChapterReportView } from '@duovita/api-client';
import { Badge } from '@duovita/ui';
import { useAdminReports, useAdminReportEvidence, useResolveAdminReport } from '../api/queries';
import { ErrorState, LoadingBlock } from '../components/feedback';
import { PageHeader } from '../components/PageHeader';
import { formatDateTime } from '../lib/format';
import { useDocumentTitle } from '../lib/useDocumentTitle';

/** Approved neutral reason codes (FR-108); ids are language-independent, labels localized. */
const REASON_LABEL_KEYS: Record<string, string> = {
	harassment: 'reports.reasonHarassment',
	'sexual-content': 'reports.reasonSexualContent',
	'violence-threat': 'reports.reasonViolenceThreat',
	doxxing: 'reports.reasonDoxxing',
	spam: 'reports.reasonSpam',
	other: 'reports.reasonOther'
};

const STATUS_FILTERS = ['', 'submitted', 'resolved'] as const;

const SCROLL_HINT_ID = 'admin-reports-scroll-hint';

const STATUS_TONE: Record<string, 'brand' | 'success'> = {
	submitted: 'brand',
	resolved: 'success'
};

/**
 * Feature #110 (FR-110): admin-only moderation surface. Lists reports, opens access-controlled
 * evidence per report and resolves with a decision note. Utilitarian and neutral: the surface
 * never editorializes about participants and shows message content only through the audited
 * evidence endpoint.
 */
export function ReportsPage() {
	const { t } = useTranslation();
	useDocumentTitle('reports.metaTitle');
	const [statusFilter, setStatusFilter] = useState<string>('');
	const reports = useAdminReports(statusFilter);

	return (
		<div>
			<PageHeader title={t('reports.title')} subtitle={t('reports.subtitle')} />

			<div className="mb-4 flex flex-wrap items-center gap-2">
				<p id="admin-reports-filter-label" className="text-sm font-medium text-(--color-ink)">
					{t('reports.filterLabel')}
				</p>
				<div role="group" aria-labelledby="admin-reports-filter-label" className="flex flex-wrap gap-2">
					{STATUS_FILTERS.map((status) => (
						<button
							key={status || 'all'}
							type="button"
							aria-pressed={statusFilter === status}
							onClick={() => setStatusFilter(status)}
							className="inline-flex h-10 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) data-[pressed=true]:border-(--color-brand) data-[pressed=true]:bg-(--color-brand-soft)"
							data-pressed={statusFilter === status}
						>
							{t(status === '' ? 'reports.filterAll' : status === 'submitted' ? 'reports.filterSubmitted' : 'reports.filterResolved')}
						</button>
					))}
				</div>
				<button
					type="button"
					onClick={() => void reports.refetch()}
					disabled={reports.isFetching}
					className="inline-flex h-10 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:opacity-60"
				>
					{t('reports.refresh')}
				</button>
			</div>

			{reports.isPending ? <LoadingBlock /> : null}
			{reports.isError ? (
				<ErrorState
					error={reports.error}
					titleKey={isApiError(reports.error) && reports.error.status === 403 ? 'errors.forbidden' : 'reports.loadError'}
					onRetry={() => void reports.refetch()}
				/>
			) : null}
			{reports.data && reports.data.length === 0 ? <p className="text-sm text-(--color-ink-muted)">{t('reports.empty')}</p> : null}

			{reports.data && reports.data.length > 0 ? (
				<>
					<p id={SCROLL_HINT_ID} className="mb-2 text-xs text-(--color-ink-muted)">
						{t('reports.scrollHint')}
					</p>
					<div
						role="region"
						aria-label={t('reports.scrollRegion')}
						aria-describedby={SCROLL_HINT_ID}
						tabIndex={0}
						className="overflow-x-auto rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) focus-visible:ring-offset-2"
					>
						<ReportsTable reports={reports.data} />
					</div>
				</>
			) : null}
		</div>
	);
}

function ReportsTable({ reports }: { reports: AdminChapterReportView[] }) {
	const { t } = useTranslation();
	return (
		<table className="w-full min-w-[52rem] border-collapse text-left text-sm">
			<caption className="sr-only">{t('reports.tableLabel')}</caption>
			<thead className="bg-(--color-surface-muted) text-xs uppercase tracking-wide text-(--color-ink-muted)">
				<tr>
					<th scope="col" className="sticky left-0 z-10 bg-(--color-surface-muted) px-4 py-3 font-semibold">
						{t('reports.idColumn')}
					</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.chapterColumn')}</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.reporterColumn')}</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.reasonColumn')}</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.statusColumn')}</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.createdColumn')}</th>
					<th scope="col" className="px-4 py-3 font-semibold">{t('reports.actionsColumn')}</th>
				</tr>
			</thead>
			<tbody>
				{reports.map((report) => (
					<ReportRow key={report.reportId} report={report} />
				))}
			</tbody>
		</table>
	);
}

function ReportRow({ report }: { report: AdminChapterReportView }) {
	const { t, i18n } = useTranslation();
	const locale = i18n.language;
	const [evidenceOpen, setEvidenceOpen] = useState(false);
	const [resolveOpen, setResolveOpen] = useState(false);
	const evidence = useAdminReportEvidence(evidenceOpen ? report.reportId : null);
	const resolved = report.status === 'resolved';
	const evidencePanelId = `report-evidence-${report.reportId}`;

	function reasonLabel(code: string): string {
		const key = REASON_LABEL_KEYS[code];
		return key ? t(key) : t('reports.unknownReason', { code });
	}

	return (
		<>
			<tr className="border-t border-(--color-line) align-top">
				<td className="sticky left-0 z-10 whitespace-nowrap bg-(--color-surface) px-4 py-3 font-mono text-xs text-(--color-ink)">
					{report.reportId}
				</td>
				<td className="px-4 py-3 font-mono text-xs text-(--color-ink-muted)">{report.chapterId}</td>
				<td className="px-4 py-3 text-(--color-ink)">{report.reporterUserName}</td>
				<td className="px-4 py-3 text-(--color-ink)">{reasonLabel(report.reasonCode)}</td>
				<td className="px-4 py-3">
					<Badge tone={STATUS_TONE[report.status] ?? 'neutral'}>{t(report.status === 'resolved' ? 'reports.statusResolved' : 'reports.statusSubmitted')}</Badge>
				</td>
				<td className="px-4 py-3 whitespace-nowrap text-(--color-ink-muted)">
					{formatDateTime(report.createdAtUtc, locale)}
					{report.resolvedAtUtc ? (
						<span className="block text-xs">{t('reports.resolvedAtColumn', { time: formatDateTime(report.resolvedAtUtc, locale) })}</span>
					) : null}
				</td>
				<td className="px-4 py-3">
					<div className="flex flex-wrap gap-2">
						<button
							type="button"
							aria-expanded={evidenceOpen}
							aria-controls={evidencePanelId}
							onClick={() => setEvidenceOpen((open) => !open)}
							className="inline-flex min-h-11 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
						>
							{t('reports.evidenceOpen')}
						</button>
						<button
							type="button"
							onClick={() => setResolveOpen(true)}
							disabled={resolved}
							className="inline-flex min-h-11 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:cursor-not-allowed disabled:opacity-60"
						>
							{t('reports.resolveOpen')}
						</button>
					</div>
					<p className="mt-2 text-xs text-(--color-ink-muted)">
						{report.messageIds.length > 0
							? t('reports.messagesCount', { count: report.messageIds.length })
							: t('reports.noMessages')}
						{report.contentRetained ? ` · ${t('reports.contentRetained')}` : ''}
					</p>
				</td>
			</tr>
			{evidenceOpen ? (
				<tr id={evidencePanelId}>
					<td colSpan={7} className="border-t border-(--color-line) bg-(--color-surface-muted) px-4 py-3">
						<EvidencePanel report={report} evidence={evidence} reasonLabel={reasonLabel(report.reasonCode)} />
					</td>
				</tr>
			) : null}
			{resolveOpen ? (
				<ResolveDialog
					report={report}
					onClose={() => setResolveOpen(false)}
					onResolved={() => setResolveOpen(false)}
				/>
			) : null}
		</>
	);
}

interface EvidencePanelProps {
	report: AdminChapterReportView;
	evidence: ReturnType<typeof useAdminReportEvidence>;
	reasonLabel: string;
}

function EvidencePanel({ report, evidence, reasonLabel }: EvidencePanelProps) {
	const { t, i18n } = useTranslation();
	const locale = i18n.language;
	const headingId = `report-evidence-title-${report.reportId}`;

	return (
		<section aria-labelledby={headingId} className="grid gap-3">
			<h3 id={headingId} className="text-sm font-semibold text-(--color-ink)">
				{t('reports.evidenceTitle')}
			</h3>
			<dl className="grid gap-x-6 gap-y-1 text-xs sm:grid-cols-2">
				<div>
					<dt className="inline text-(--color-ink-muted)">{t('reports.evidenceReporter')} </dt>
					<dd className="inline text-(--color-ink)">{evidence.data?.reporterUserName ?? report.reporterUserName}</dd>
				</div>
				<div>
					<dt className="inline text-(--color-ink-muted)">{t('reports.evidenceReason')} </dt>
					<dd className="inline text-(--color-ink)">{reasonLabel}</dd>
				</div>
				<div>
					<dt className="inline text-(--color-ink-muted)">{t('reports.evidenceCreatedAt')} </dt>
					<dd className="inline text-(--color-ink)">{formatDateTime(evidence.data?.createdAtUtc ?? report.createdAtUtc, locale)}</dd>
				</div>
				<div>
					<dt className="inline text-(--color-ink-muted)">{t('reports.evidenceResolvedAt')} </dt>
					<dd className="inline text-(--color-ink)">
						{formatDateTime(evidence.data?.resolvedAtUtc ?? report.resolvedAtUtc, locale) || t('reports.statusSubmitted')}
					</dd>
				</div>
			</dl>

			{evidence.isPending ? <p className="text-xs text-(--color-ink-muted)" role="status">{t('reports.evidenceLoading')}</p> : null}
			{evidence.isError ? (
				<p className="text-xs text-(--color-danger)" role="alert">{t('reports.evidenceError')}</p>
			) : null}
			{evidence.data?.contentRemoved ? (
				<p className="text-xs text-(--color-ink-muted)" role="note">{t('reports.evidenceContentRemoved')}</p>
			) : null}

			{evidence.data ? (
				evidence.data.messages.length === 0 ? (
					<p className="text-xs text-(--color-ink-muted)">{t('reports.evidenceEmpty')}</p>
				) : (
					<ul className="grid gap-2">
						{evidence.data.messages.map((message) => (
							<li key={message.messageId} className="rounded-(--radius-md) bg-(--color-surface) p-2 text-xs">
								<p className="font-medium text-(--color-ink)">
									{t('reports.evidenceMessageSeq', { seq: message.seq })} · {t('reports.evidenceMessageFrom', { sender: message.senderUserName, time: formatDateTime(message.createdAtUtc, locale) })}
								</p>
								<p className="mt-1 min-w-0 whitespace-pre-wrap break-words text-(--color-ink)">{message.body}</p>
							</li>
						))}
					</ul>
				)
			) : null}
		</section>
	);
}

interface ResolveDialogProps {
	report: AdminChapterReportView;
	onClose: () => void;
	onResolved: () => void;
}

function ResolveDialog({ report, onClose, onResolved }: ResolveDialogProps) {
	const { t } = useTranslation();
	const dialogRef = useRef<HTMLDialogElement>(null);
	const [note, setNote] = useState('');
	const [submitted, setSubmitted] = useState(false);
	const resolve = useResolveAdminReport(report.reportId);

	useEffect(() => {
		const dialog = dialogRef.current;
		if (dialog && !dialog.open) dialog.showModal();
	}, []);

	// Close only after the resolve succeeded and the list has the updated row.
	useEffect(() => {
		if (resolve.isSuccess) onResolved();
	}, [resolve.isSuccess, onResolved]);

	const noteTrimmed = note.trim();
	const canSubmit = !resolve.isPending;

	return (
		<dialog
			ref={dialogRef}
			aria-labelledby={`admin-resolve-title-${report.reportId}`}
			aria-describedby={`admin-resolve-description-${report.reportId}`}
			onClose={onClose}
			className="w-[calc(100%-2rem)] max-w-md rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-0 text-(--color-ink) shadow-(--shadow-soft) backdrop:bg-black/40"
		>
			<form
				className="space-y-4 p-5"
				onSubmit={(event) => {
					event.preventDefault();
					setSubmitted(true);
					if (noteTrimmed.length > 0) resolve.mutate(noteTrimmed);
				}}
			>
				<div>
					<h2 id={`admin-resolve-title-${report.reportId}`} className="text-lg font-semibold">
						{t('reports.resolveTitle')}
					</h2>
					<p id={`admin-resolve-description-${report.reportId}`} className="mt-2 text-sm text-(--color-ink-muted)">
						{t('reports.resolveIntro')}
					</p>
				</div>

				<label htmlFor="admin-resolve-note" className="block text-sm font-medium text-(--color-ink)">
					{t('reports.resolveNoteLabel')}
				</label>
				<textarea
					id="admin-resolve-note"
					value={note}
					onChange={(event) => setNote(event.target.value)}
					rows={3}
					aria-invalid={submitted && noteTrimmed.length === 0 ? true : undefined}
					className="min-h-11 w-full rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) p-2 text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
				/>
				{submitted && noteTrimmed.length === 0 ? (
					<p className="text-xs text-(--color-danger)" role="alert">
						{t('reports.resolveNoteRequired')}
					</p>
				) : null}
				{resolve.isError ? (
					<p className="text-xs text-(--color-danger)" role="alert">
						{t('reports.resolveError')}
					</p>
				) : null}

				<div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
					<button
						type="button"
						onClick={() => dialogRef.current?.close()}
						disabled={resolve.isPending}
						className="inline-flex min-h-11 items-center rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm font-medium text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:opacity-60"
					>
						{t('reports.resolveCancel')}
					</button>
					<button
						type="submit"
						disabled={!canSubmit}
						className="inline-flex min-h-11 items-center rounded-(--radius-md) bg-(--color-brand) px-4 text-sm font-semibold text-(--color-brand-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus) disabled:cursor-not-allowed disabled:opacity-60"
					>
						{resolve.isPending ? t('reports.resolveSubmitting') : t('reports.resolveSubmit')}
					</button>
				</div>
			</form>
		</dialog>
	);
}
