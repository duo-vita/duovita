import { useEffect, useRef, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, Badge, Button } from '@duovita/ui';
import { SafetyMenu } from './SafetyMenu';
import {
	chapterTranslationKeys,
	localizeText,
	type ChapterConnectionState,
	type ChapterLocale,
	type ChapterParticipant,
	type ChapterStage
} from './types';

interface ChapterShellProps {
	readonly locale: ChapterLocale;
	readonly stage: ChapterStage;
	readonly stageLabel: string;
	readonly balance: number;
	readonly currency: string;
	readonly participants: readonly ChapterParticipant[];
	readonly connection: ChapterConnectionState;
	readonly action: ReactNode;
	readonly room: ReactNode;
	readonly support?: ReactNode;
	readonly focusVersion?: number | string;
	readonly isBusy?: boolean;
	/** Feature #52: block action availability (terminal contact prevention). */
	readonly canBlock?: boolean;
	readonly onBlockConfirmed?: () => void;
	readonly onRefresh: () => void;
	readonly onPause: () => void;
	readonly onLeaveConfirmed: () => void;
}

export function ChapterShell({
	locale,
	stage,
	stageLabel,
	balance,
	currency,
	participants,
	connection,
	action,
	room,
	support,
	focusVersion,
	isBusy = false,
	canBlock,
	onBlockConfirmed,
	onRefresh,
	onPause,
	onLeaveConfirmed
}: ChapterShellProps) {
	const { t } = useTranslation();
	const actionRef = useRef<HTMLElement>(null);
	const keys = chapterTranslationKeys.shell;
	const readOnly = connection !== 'connected';

	useEffect(() => {
		actionRef.current?.focus();
	}, [stage, focusVersion]);

	const connectionLabel =
		connection === 'connected'
			? t(keys.connected)
			: connection === 'reconnecting'
				? t(keys.reconnecting)
				: t(keys.offline);

	return (
		<div id="chapter-content" className="chapter-page mx-auto w-full max-w-6xl space-y-4">
			<header className="flex flex-col gap-3 rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-4 shadow-(--shadow-soft) sm:flex-row sm:items-start sm:justify-between">
				<div className="min-w-0 space-y-1">
					<div className="flex flex-wrap items-center gap-2">
						<h1
							id="chapter-stage-title"
							tabIndex={-1}
							className="text-2xl font-semibold tracking-tight text-(--color-ink) outline-none"
						>
							{t(keys.title)}
						</h1>
						<Badge>{stageLabel}</Badge>
					</div>
					<p className="max-w-2xl text-sm text-(--color-ink-muted)">{t(keys.goal)}</p>
				</div>
				<div className="flex min-w-0 flex-wrap items-center gap-2">
					<Button variant="secondary" onClick={onRefresh} disabled={isBusy} className="min-w-0">
						{t(keys.refresh)}
					</Button>
					<SafetyMenu
						onPause={onPause}
						onLeaveConfirmed={onLeaveConfirmed}
						isBusy={isBusy}
						isReadOnly={readOnly}
						canBlock={canBlock}
						onBlockConfirmed={onBlockConfirmed}
					/>
				</div>
			</header>

			<section aria-label={t(keys.participants)} className="rounded-(--radius-lg) border border-(--color-line) bg-(--color-surface) p-4">
				<div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
					<p className="text-sm text-(--color-ink-muted)">
						{t(keys.balance)}:{' '}
						<strong className="text-base text-(--color-ink)">
							{t(keys.balanceValue, { amount: balance, currency })}
						</strong>
					</p>
					<ul className="flex min-w-0 flex-wrap gap-2">
						{participants.map((participant) => (
							<li key={participant.participantId}>
								<Badge tone={participant.isSelf ? 'brand' : 'neutral'} className="max-w-full flex-wrap">
									<span className="break-words">{localizeText(participant.displayName, locale)}</span>
									<span aria-hidden="true">·</span>
									<span className="break-words font-normal">
										{localizeText(participant.readinessLabel, locale)}
									</span>
									{participant.isSelf ? <span className="sr-only">{t(keys.you)}</span> : null}
								</Badge>
							</li>
						))}
					</ul>
				</div>
			</section>

			<div className="chapter-layout grid gap-4 md:grid-cols-[minmax(0,1.1fr)_minmax(20rem,0.9fr)] md:items-start">
				<div className="min-w-0">{room}</div>
				<section
					ref={actionRef}
					tabIndex={-1}
					className="min-w-0 rounded-(--radius-lg) outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
					aria-label={`${t(keys.action)}: ${stageLabel}`}
				>
					{readOnly ? (
						<Alert tone="info" role="status" className="mb-4">
							<AlertDescription>{connectionLabel}</AlertDescription>
							<div className="mt-3">
								<Button variant="secondary" onClick={onRefresh} disabled={isBusy}>
									{t(keys.refresh)}
								</Button>
							</div>
						</Alert>
					) : null}
					<div aria-disabled={readOnly || undefined}>{action}</div>
				</section>
			</div>

			{support ? <section className="min-w-0">{support}</section> : null}
		</div>
	);
}
