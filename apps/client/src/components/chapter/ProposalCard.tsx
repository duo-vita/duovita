import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button, Card, CardDescription, CardTitle } from '@duovita/ui';
import {
	chapterTranslationKeys,
	localizeText,
	type ChapterLocale,
	type ChapterProposal
} from './types';

interface ProposalCardProps {
	readonly locale: ChapterLocale;
	readonly proposal: ChapterProposal;
	readonly isBusy?: boolean;
	readonly isReadOnly?: boolean;
	readonly onConfirm: () => void;
	readonly onDecline: () => void;
	readonly onSuggestAnother: () => void;
	readonly onWithdraw: () => void;
	readonly onRefresh: () => void;
}

export function ProposalCard({
	locale,
	proposal,
	isBusy = false,
	isReadOnly = false,
	onConfirm,
	onDecline,
	onSuggestAnother,
	onWithdraw,
	onRefresh
}: ProposalCardProps) {
	const { t } = useTranslation();
	const keys = chapterTranslationKeys.proposal;
	const disabled = isBusy || isReadOnly || proposal.isStale;
	const itemName = localizeText(proposal.item.name, locale);
	const proposerName = localizeText(proposal.proposer.displayName, locale);

	return (
		<Card>
			<CardTitle>{t(keys.title)}</CardTitle>
			<CardDescription>{itemName}</CardDescription>

			{proposal.isStale ? (
				<Alert tone="info" className="mt-4">
					<AlertTitle>{t(keys.staleTitle)}</AlertTitle>
					<AlertDescription>{t(keys.staleBody)}</AlertDescription>
					<Button variant="secondary" className="mt-3" onClick={onRefresh} disabled={isBusy}>
						{t(keys.refresh)}
					</Button>
				</Alert>
			) : null}

			<dl className="mt-4 grid gap-3 text-sm sm:grid-cols-2">
				<div>
					<dt className="text-(--color-ink-muted)">{t(keys.proposedBy)}</dt>
					<dd className="font-medium text-(--color-ink)">
						{proposal.isCurrentUserProposer ? t(keys.youProposed) : proposerName}
					</dd>
				</div>
				<div>
					<dt className="text-(--color-ink-muted)">{t(keys.quantity)}</dt>
					<dd className="font-medium text-(--color-ink)">{proposal.quantity}</dd>
				</div>
				<div>
					<dt className="text-(--color-ink-muted)">{t(keys.currentBalance)}</dt>
					<dd className="font-medium text-(--color-ink)">
						{t(keys.balanceValue, { amount: proposal.currentBalance, currency: proposal.currency })}
					</dd>
				</div>
				<div>
					<dt className="text-(--color-ink-muted)">{t(keys.projectedBalance)}</dt>
					<dd className="font-medium text-(--color-ink)">
						{t(keys.balanceValue, { amount: proposal.projectedBalance, currency: proposal.currency })}
					</dd>
				</div>
			</dl>

			<p className="mt-4 text-sm text-(--color-ink-muted)">{t(keys.notSpent)}</p>
			<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
				{proposal.isCurrentUserProposer ? (
					<Button variant="secondary" className="w-full sm:w-auto" onClick={onWithdraw} disabled={disabled}>
						{isBusy ? t(keys.sending) : t(keys.withdraw)}
					</Button>
				) : (
					<>
						<Button className="w-full sm:w-auto" onClick={onConfirm} disabled={disabled}>
							{isBusy ? t(keys.sending) : t(keys.confirm)}
						</Button>
						<Button variant="secondary" className="w-full sm:w-auto" onClick={onDecline} disabled={disabled}>
							{t(keys.decline)}
						</Button>
						<Button variant="ghost" className="w-full sm:w-auto" onClick={onSuggestAnother} disabled={disabled}>
							{t(keys.suggestAnother)}
						</Button>
					</>
				)}
			</div>
			<p className="mt-3 text-xs text-(--color-ink-muted)">{t(keys.declineHint)}</p>
		</Card>
	);
}
