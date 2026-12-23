import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ChapterFeedbackAckView } from '@duovita/api-client';
import { Alert, AlertDescription, AlertTitle, Button, CardDescription, CardTitle } from '@duovita/ui';
import { useSubmitChapterFeedback } from '../../api/mutations';
import {
	CHAPTER_FEEDBACK_CHOICES,
	chapterFeedbackClosed,
	chapterFeedbackErrorKey,
	type ChapterFeedbackChoice
} from '../../lib/chapterFeedback';

interface CompletionFeedbackProps {
	readonly chapterId: string;
}

/** Button order is the approved presentation order; labels come from i18n only. */
const CHOICE_ORDER: readonly ChapterFeedbackChoice[] = [
	CHAPTER_FEEDBACK_CHOICES.anotherChapter,
	CHAPTER_FEEDBACK_CHOICES.notNow,
	CHAPTER_FEEDBACK_CHOICES.skip
];

const CHOICE_LABEL_KEYS: Record<ChapterFeedbackChoice, string> = {
	[CHAPTER_FEEDBACK_CHOICES.anotherChapter]: 'chapter.complete.feedback.again',
	[CHAPTER_FEEDBACK_CHOICES.notNow]: 'chapter.complete.feedback.not-now',
	[CHAPTER_FEEDBACK_CHOICES.skip]: 'chapter.complete.feedback.skip'
};

/**
 * Feature #54 (T012, FR-301/302/309): the optional private completion feedback control.
 *
 * - Exactly the three approved choices; "Skip" never sends anything (no PUT, no answer row)
 *   and confirms neutrally — declining never reads as failure and there is no confirmation
 *   trap.
 * - Submitting is non-blocking: no modal, the participant can leave the screen at any time.
 * - After a submission the recorded/changed state is announced politely and the choices stay
 *   available: resubmitting replaces the answer and the latest choice wins (server-side).
 * - 409 (retention closed) and 403 (contact prevention) retire the control with one neutral
 *   localized line each; the raw problem detail is never rendered.
 * - Nothing about the other participant's answer is fetched or displayed anywhere — there is
 *   no read endpoint by design and none is invented here.
 */
export function CompletionFeedback({ chapterId }: CompletionFeedbackProps) {
	const { t } = useTranslation();
	const submit = useSubmitChapterFeedback(chapterId);
	const [ack, setAck] = useState<ChapterFeedbackAckView | null>(null);
	const [skipped, setSkipped] = useState(false);

	const retired = submit.isError && chapterFeedbackClosed(submit.error);

	const choose = (choice: ChapterFeedbackChoice): void => {
		if (choice === CHAPTER_FEEDBACK_CHOICES.skip) {
			// Skipping is a first-class local outcome: no request, no answer, no penalty.
			setSkipped(true);
			return;
		}
		setSkipped(false);
		submit.mutate(choice, {
			onSuccess: (next) => setAck(next)
		});
	};

	return (
		<div data-testid="completion-feedback">
			<CardTitle>{t('chapter.complete.feedbackTitle')}</CardTitle>
			<CardDescription className="mt-2">{t('chapter.complete.feedbackBody')}</CardDescription>

			{retired ? (
				<Alert tone="info" role="status" className="mt-4">
					<AlertTitle>{t(chapterFeedbackErrorKey(submit.error))}</AlertTitle>
				</Alert>
			) : (
				<>
					<div className="mt-4 flex flex-col gap-2 sm:flex-row sm:flex-wrap">
						{CHOICE_ORDER.map((choice) => (
							<Button
								key={choice}
								variant={
									ack?.choice === choice && !submit.isPending ? 'primary' : 'secondary'
								}
								aria-pressed={ack?.choice === choice && !submit.isPending}
								disabled={submit.isPending}
								onClick={() => choose(choice)}
							>
								{t(CHOICE_LABEL_KEYS[choice])}
							</Button>
						))}
					</div>
					<div role="status" aria-live="polite" className="mt-3">
						{submit.isPending ? (
							<p className="text-xs text-(--color-ink-muted)">{t('chapter.complete.feedbackSending')}</p>
						) : null}
						{!submit.isPending && submit.isError ? (
							<Alert tone="info" role="alert" className="mt-1">
								<AlertTitle>{t(chapterFeedbackErrorKey(submit.error))}</AlertTitle>
								<AlertDescription className="mt-1 text-xs text-(--color-ink-muted)">
									{t('chapter.complete.feedbackChangeable')}
								</AlertDescription>
							</Alert>
						) : null}
						{!submit.isPending && !submit.isError && ack ? (
							<div>
								<p className="text-sm text-(--color-ink)">
									{t(
										ack.state === 'changed'
											? 'chapter.complete.feedbackChanged'
											: 'chapter.complete.feedbackRecorded'
									)}
								</p>
								<p className="mt-1 text-xs text-(--color-ink-muted)">
									{t('chapter.complete.feedbackChangeable')}
								</p>
							</div>
						) : null}
						{!submit.isPending && !submit.isError && !ack && skipped ? (
							<p className="text-sm text-(--color-ink)">
								{t('chapter.complete.feedbackSkipNote')}
							</p>
						) : null}
					</div>
				</>
			)}
			<p className="mt-3 text-xs text-(--color-ink-muted)">{t('chapter.complete.feedbackPrivate')}</p>
		</div>
	);
}
