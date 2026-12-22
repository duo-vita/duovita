import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router-dom';
import { Alert, AlertDescription, AlertTitle, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import { useAcceptPairInvitation } from '../api/mutations';
import { useDocumentTitle } from '../lib/useDocumentTitle';

export function PairInvitationPage() {
	const { invitationId = '' } = useParams();
	const navigate = useNavigate();
	const { t, i18n } = useTranslation();
	const accept = useAcceptPairInvitation();
	const [token, setToken] = useState('');
	const [adultConfirmed, setAdultConfirmed] = useState(false);
	const [privacyAcknowledged, setPrivacyAcknowledged] = useState(false);
	const validInvitation = invitationId.length > 0;
	const canAccept = validInvitation && token.trim().length > 0 && adultConfirmed && privacyAcknowledged;
	useDocumentTitle('invitation.metaTitle');

	function submit(event: FormEvent<HTMLFormElement>): void {
		event.preventDefault();
		if (!canAccept) return;
		const enteredToken = token;
		setToken('');
		accept.mutate(
			{
				invitationId,
				request: {
					token: enteredToken,
					adultConfirmed,
					privacyAcknowledged,
					privacyVersion: 'privacy-v1',
					locale: i18n.language.startsWith('ru') ? 'ru' : 'en'
				}
			},
			{
				onSuccess: (result) => navigate(`/chapters/${result.chapterId}`, { replace: true })
			}
		);
	}

	return (
		<Card className="mx-auto max-w-xl">
			<CardTitle>{t('invitation.title')}</CardTitle>
			<CardDescription>{t('invitation.syntheticOnly')}</CardDescription>

			{!validInvitation ? (
				<Alert tone="danger" className="mt-4" role="alert">
					<AlertTitle>{t('invitation.invalidTitle')}</AlertTitle>
					<AlertDescription>{t('invitation.invalidBody')}</AlertDescription>
				</Alert>
			) : (
				<form className="mt-4 space-y-4" onSubmit={submit} autoComplete="off">
					<p className="text-sm text-(--color-ink-muted)">{t('invitation.body')}</p>
					<div>
						<label htmlFor="invitation-token" className="text-sm font-medium text-(--color-ink)">{t('invitation.tokenLabel')}</label>
						<input
							id="invitation-token"
							name="invitation-token"
							type="password"
							value={token}
							onChange={(event) => setToken(event.target.value)}
							autoComplete="off"
							autoCapitalize="off"
							spellCheck={false}
							aria-describedby="invitation-token-hint"
							className="mt-2 min-h-11 w-full rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
						/>
						<p id="invitation-token-hint" className="mt-2 text-xs text-(--color-ink-muted)">{t('invitation.tokenHint')}</p>
					</div>
					<label className="flex min-h-11 items-start gap-3 rounded-(--radius-md) border border-(--color-line) p-3 text-sm">
						<input
							type="checkbox"
							checked={adultConfirmed}
							onChange={(event) => setAdultConfirmed(event.target.checked)}
							className="mt-1 size-4"
						/>
						<span>{t('invitation.adult')}</span>
					</label>
					<label className="flex min-h-11 items-start gap-3 rounded-(--radius-md) border border-(--color-line) p-3 text-sm">
						<input
							type="checkbox"
							checked={privacyAcknowledged}
							onChange={(event) => setPrivacyAcknowledged(event.target.checked)}
							className="mt-1 size-4"
						/>
						<span>{t('invitation.privacy')}</span>
					</label>
					<Button className="w-full" type="submit" disabled={accept.isPending || !canAccept}>
						{accept.isPending ? t('invitation.accepting') : t('invitation.accept')}
					</Button>
					{accept.isError ? (
						<Alert tone="danger" role="alert">
							<AlertTitle>{t('invitation.errorTitle')}</AlertTitle>
							<AlertDescription>{t('invitation.errorBody')}</AlertDescription>
						</Alert>
					) : null}
				</form>
			)}
		</Card>
	);
}
