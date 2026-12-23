import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { Bot } from 'lucide-react';
import { Alert, AlertDescription, AlertTitle, Card, CardTitle } from '@duovita/ui';
import { useReminders, useReminderSettings } from '../../api/queries';
import { formatDateTime } from '../../lib/format';
import { reminderTextKey } from '../../lib/progression';

/**
 * Feature #53 (T013, FR-208/210/211): renders persisted in-app reminder deliveries. Every item
 * opens with the explicit system identity ("Life Agent (system)") — the reminder is always
 * clearly the system speaking, never a partner, and carries only the neutral localized line
 * for the pending shared action. Items are hidden while reminders are opted out; opting out is
 * presented as a normal setting, never as a failure or a penalty.
 */
export function RemindersPanel() {
	const { t, i18n } = useTranslation();
	const settings = useReminderSettings();
	const reminders = useReminders();

	// Supplementary surface: while either read is loading or failing the panel stays quiet
	// instead of raising an error banner over the worlds screen.
	if (settings.isPending || settings.isError || reminders.isPending || reminders.isError) return null;

	const optedOut = settings.data.optIn !== true;
	const items = reminders.data;

	return (
		<Card className="mt-6" data-testid="reminders-panel">
			<div className="flex flex-wrap items-start justify-between gap-3">
				<CardTitle className="text-base">{t('reminder.panelTitle')}</CardTitle>
				<Link
					to="/reminders/settings"
					className="inline-flex min-h-11 items-center rounded-(--radius-sm) px-2 text-sm font-medium text-(--color-brand-ink) underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
				>
					{t('reminder.settingsLink')}
				</Link>
			</div>
			{optedOut ? (
				<Alert tone="info" role="status" className="mt-3">
					<AlertTitle>{t('reminder.off')}</AlertTitle>
				</Alert>
			) : items.length === 0 ? (
				<p className="mt-3 text-sm text-(--color-ink-muted)" role="status">
					{t('reminder.empty')}
				</p>
			) : (
				<ol className="mt-3 grid gap-3" aria-label={t('reminder.panelTitle')}>
					{items.map((item) => (
						<li key={item.deliveryId}>
							<Alert tone="info">
								<AlertTitle className="flex items-center gap-2">
									<Bot aria-hidden="true" className="size-4 shrink-0" />
									<span>{t('reminder.systemIdentity')}</span>
								</AlertTitle>
								<AlertDescription>
									{t(reminderTextKey(item.kind, item.messageKey))}
									{formatDateTime(item.createdAtUtc, i18n.language) ? (
										<span className="mt-1 block text-xs text-(--color-ink-muted)">
											{formatDateTime(item.createdAtUtc, i18n.language)}
										</span>
									) : null}
								</AlertDescription>
							</Alert>
						</li>
					))}
				</ol>
			)}
		</Card>
	);
}
