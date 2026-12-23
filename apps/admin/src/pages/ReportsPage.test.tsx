import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { installFetchMock } from '@duovita/api-client/testing';
import { initI18n } from '../i18n';
import { renderWithProviders } from '../test/render';
import { ReportsPage } from './ReportsPage';

const REPORT_ID = '30000000-0000-4000-8000-000000000001';

interface StubReply {
	status: number;
	body?: unknown;
	headers?: Record<string, string>;
}

interface StubReport {
	reportId: string;
	chapterId: string;
	reporterUserName: string;
	reporterParticipantId: string;
	reasonCode: string;
	messageIds: string[];
	status: string;
	decisionNote: string | null;
	createdAtUtc: string;
	resolvedAtUtc: string | null;
	contentRetained: boolean;
}

/**
 * Contract-faithful stand-in for the three /api/admin/reports endpoints that the shared
 * packages/api-client mock does not own (outside this slice's write scope). Evidence access is
 * counted so a test can assert the audited GET happens only while a report is expanded.
 */
class AdminReportsStub {
	reports: StubReport[] = [];
	evidenceAccessCounts = new Map<string, number>();

	constructor() {
		this.reports.push({
			reportId: REPORT_ID,
			chapterId: 'first-home-alice-bob',
			reporterUserName: 'alice',
			reporterParticipantId: 'participant-alice',
			reasonCode: 'harassment',
			messageIds: ['00000000-0000-4000-8000-000000000101'],
			status: 'submitted',
			decisionNote: null,
			createdAtUtc: '2026-01-01T10:00:00Z',
			resolvedAtUtc: null,
			contentRetained: true
		});
	}

	private evidence(reportId: string): StubReply | null {
		const report = this.reports.find((entry) => entry.reportId === reportId);
		if (!report) return { status: 404, body: { title: 'Not Found', status: 404, detail: 'Report not found.', traceId: null, errors: null } };
		this.evidenceAccessCounts.set(reportId, (this.evidenceAccessCounts.get(reportId) ?? 0) + 1);
		return {
			status: 200,
			body: {
				reportId,
				chapterId: report.chapterId,
				reasonCode: report.reasonCode,
				status: report.status,
				reporterUserName: report.reporterUserName,
				createdAtUtc: report.createdAtUtc,
				resolvedAtUtc: report.resolvedAtUtc,
				referencedMessageIds: report.messageIds,
				messages: report.messageIds.map((messageId, index) => ({
					messageId,
					chapterId: report.chapterId,
					seq: index + 1,
					senderUserName: 'bob',
					senderParticipantId: 'participant-bob',
					body: `Сообщение доказательства №${index + 1}`,
					createdAtUtc: '2026-01-01T09:59:00Z'
				})),
				contentRemoved: !report.contentRetained
			}
		};
	}

	private resolve(reportId: string, decisionNote: string): StubReply {
		const report = this.reports.find((entry) => entry.reportId === reportId);
		if (!report) return { status: 404, body: { title: 'Not Found', status: 404, detail: 'Report not found.', traceId: null, errors: null } };
		if (!decisionNote.trim()) return { status: 400, body: { title: 'Bad Request', status: 400, detail: 'A decision note is required.', traceId: null, errors: null } };
		report.status = 'resolved';
		report.decisionNote = decisionNote;
		report.resolvedAtUtc = '2026-01-01T11:00:00Z';
		return { status: 200, body: report };
	}

	handle(url: string, method: string, body: unknown): StubReply | null {
		const path = new URL(url, 'http://duovita.test').pathname;
		const listMatch = path.match(/^\/api\/admin\/reports$/);
		if (listMatch && method === 'GET') {
			const status = new URL(url, 'http://duovita.test').searchParams.get('status');
			return {
				status: 200,
				body: status ? this.reports.filter((report) => report.status === status) : this.reports
			};
		}
		const evidenceMatch = path.match(/^\/api\/admin\/reports\/([^/]+)\/evidence$/);
		if (evidenceMatch && method === 'GET') return this.evidence(decodeURIComponent(evidenceMatch[1] ?? ''));
		const resolveMatch = path.match(/^\/api\/admin\/reports\/([^/]+)\/resolve$/);
		if (resolveMatch && method === 'POST') {
			return this.resolve(decodeURIComponent(resolveMatch[1] ?? ''), String((body as { decisionNote?: unknown })?.decisionNote ?? ''));
		}
		return null;
	}
}

describe('admin reports moderation surface', () => {
	let stub: AdminReportsStub;
	let uninstall: () => void;

	beforeEach(async () => {
		await initI18n('ru');
		const installed = installFetchMock();
		uninstall = installed.uninstall;
		stub = new AdminReportsStub();
		const contractFetch = globalThis.fetch;
		globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
			const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
			const stubbed = stub.handle(url, init?.method ?? 'GET', typeof init?.body === 'string' ? JSON.parse(init.body) : undefined);
			if (stubbed) {
				return new Response(stubbed.body === undefined ? null : JSON.stringify(stubbed.body), {
					status: stubbed.status,
					headers: stubbed.headers
				});
			}
			return contractFetch(input, init);
		};
	});

	afterEach(() => uninstall());

	it('lists reports with localized reason, status and attached message count', async () => {
		renderWithProviders(<ReportsPage />, { router: false });

		expect(await screen.findByRole('heading', { level: 1, name: 'Отчёты участников' })).toBeInTheDocument();
		expect(await screen.findByText('alice')).toBeInTheDocument();
		expect(screen.getByText('Недоброжелательные или оскорбительные сообщения')).toBeInTheDocument();
		expect(screen.getByText('Нерешённый')).toBeInTheDocument();
		expect(screen.getByText(/1 сообщение/)).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Открыть доказательства' })).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Решить' })).toBeEnabled();
	});

	it('opens the audited evidence only for the expanded report and shows message content', async () => {
		const user = userEvent.setup();
		renderWithProviders(<ReportsPage />, { router: false });

		expect(await screen.findByText('alice')).toBeInTheDocument();
		expect(stub.evidenceAccessCounts.get(REPORT_ID)).toBeUndefined();

		await user.click(screen.getByRole('button', { name: 'Открыть доказательства' }));
		// Time rendering follows the runner time zone; assert the date and author without the clock.
		expect(await screen.findByText(/Сообщение №1 · bob, 01\.01\.2026/)).toBeInTheDocument();
		expect(screen.getByText('Сообщение доказательства №1')).toBeInTheDocument();
		expect(stub.evidenceAccessCounts.get(REPORT_ID)).toBe(1);

		// The toggle keeps one audited read per open; collapsing stops further access.
		await user.click(screen.getByRole('button', { name: 'Открыть доказательства' }));
		expect(screen.queryByText('Сообщение доказательства №1')).not.toBeInTheDocument();
		expect(stub.evidenceAccessCounts.get(REPORT_ID)).toBe(1);
	});

	it('resolves a report with a required decision note and refreshes the row', async () => {
		const user = userEvent.setup();
		renderWithProviders(<ReportsPage />, { router: false });

		await screen.findByText('alice');
		await user.click(screen.getByRole('button', { name: 'Решить' }));

		const dialog = screen.getByRole('dialog', { name: 'Решить отчёт' });
		const submit = within(dialog).getByRole('button', { name: 'Сохранить решение' });

		// Empty notes are rejected locally before the request.
		await user.click(submit);
		expect(screen.getByText('Добавьте пометку с решением.')).toBeInTheDocument();
		expect(stub.reports[0]?.status).toBe('submitted');

		await user.type(screen.getByLabelText('Пометка с решением'), 'Проверено; нарушений не выявлено.');
		await user.click(submit);

		await waitFor(() => expect(stub.reports[0]?.status).toBe('resolved'));
		expect(await screen.findByText('Решённый')).toBeInTheDocument();
		expect(screen.getByRole('button', { name: 'Решить' })).toBeDisabled();
	});

	it('filters the list by status through the contract query parameter', async () => {
		const user = userEvent.setup();
		renderWithProviders(<ReportsPage />, { router: false });

		await screen.findByText('alice');
		await user.click(screen.getByRole('button', { name: 'Решённые' }));
		await waitFor(() => expect(screen.getByText('Отчётов нет.')).toBeInTheDocument());
		await user.click(screen.getByRole('button', { name: 'Нерешённые' }));
		expect(await screen.findByText('alice')).toBeInTheDocument();
	});

	it('keeps the resolve dialog usable when the resolve request fails', async () => {
		const user = userEvent.setup();
		renderWithProviders(<ReportsPage />, { router: false });

		await screen.findByText('alice');
		const originalFetch = globalThis.fetch;
		globalThis.fetch = async () => new Response(JSON.stringify({ title: 'Conflict', status: 409 }), { status: 409 });
		await user.click(screen.getByRole('button', { name: 'Решить' }));
		await user.type(screen.getByLabelText('Пометка с решением'), 'Пометка решения');
		await user.click(screen.getByRole('button', { name: 'Сохранить решение' }));

		expect(await screen.findByText('Не удалось сохранить решение. Повторите попытку.')).toBeInTheDocument();
		expect(screen.getByRole('dialog', { name: 'Решить отчёт' })).toBeInTheDocument();
		expect(stub.reports[0]?.status).toBe('submitted');
		globalThis.fetch = originalFetch;
	});

	it('renders the filter and table regions with accessible names', async () => {
		renderWithProviders(<ReportsPage />, { router: false });

		expect(await screen.findByRole('region', { name: 'Таблица отчётов, прокручивается по горизонтали' })).toBeInTheDocument();
		expect(screen.getByRole('group', { name: 'Фильтр по статусу' })).toBeInTheDocument();
		expect(screen.getByRole('table', { name: 'Список отчётов' })).toBeInTheDocument();
	});
});
