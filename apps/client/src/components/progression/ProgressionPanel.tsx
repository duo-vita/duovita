import { useTranslation } from 'react-i18next';
import { Link } from 'react-router-dom';
import { Alert, AlertDescription, AlertTitle, Button, Card, CardTitle } from '@duovita/ui';
import { useProgress } from '../../api/queries';
import { PROGRESSION_STATES, progressionTextKey } from '../../lib/progression';

/**
 * Feature #53 (T011, FR-201/202/212): renders the authoritative next step of the curated
 * sequence, or the neutral sequence-complete/paused state. Copy comes only from the localized
 * message key the server emits — never urgency, never a countdown. When the caller has no live
 * pair chapter (404 -> null) or the pair ended, the panel renders nothing at all.
 */
export function ProgressionPanel() {
	const { t } = useTranslation();
	const progress = useProgress();

	if (progress.isPending || progress.isError) return null;
	const view = progress.data;
	if (!view || view.state === PROGRESSION_STATES.ended) return null;

	const textKey = progressionTextKey(view.messageKey);

	return (
		<Card className="mt-6" data-testid="progression-panel">
			<CardTitle className="text-base">{t('progression.panelTitle')}</CardTitle>
			<Alert tone="info" role="status" className="mt-3">
				<AlertTitle>{t(textKey)}</AlertTitle>
				{view.state === PROGRESSION_STATES.inProgress && view.currentChapterId ? (
					<AlertDescription>
						<Button asChild variant="secondary" className="mt-2">
							<Link to={`/chapters/${view.currentChapterId}`}>{t('worlds.continueChapter')}</Link>
						</Button>
					</AlertDescription>
				) : null}
			</Alert>
		</Card>
	);
}
