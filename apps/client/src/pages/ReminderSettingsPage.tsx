import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { ReminderSettingsForm } from '../components/progression/ReminderSettingsForm';
import { PageHeader } from '../components/layout/PageHeader';
import { useDocumentTitle } from '../lib/useDocumentTitle';

/**
 * Feature #53 (T012): the opt-in reminder settings surface. Back link keeps the worlds
 * screen one click away; all copy is localized RU/EN (FR-212).
 */
export function ReminderSettingsPage() {
	const { t } = useTranslation();
	useDocumentTitle('reminderSettings.metaTitle');

	return (
		<>
			<PageHeader title={t('reminderSettings.title')} subtitle={t('reminderSettings.intro')} />
			<Link
				to="/"
				className="mb-4 inline-flex min-h-11 items-center rounded-(--radius-sm) text-sm font-medium text-(--color-brand-ink) underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
			>
				{t('worlds.title')}
			</Link>
			<ReminderSettingsForm />
		</>
	);
}
