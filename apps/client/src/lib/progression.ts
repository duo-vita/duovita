/**
 * Feature #53 progression/reminder localization helpers (FR-208, FR-212).
 *
 * The server emits stable message KEYS only (`src/DuoVita.Application/Progression/
 * ProgressionModel.cs`); this module is the single client-side mapping from those keys to
 * app-owned i18n keys. Unknown or missing keys resolve to a neutral generic line — a raw
 * server key is never rendered to a participant.
 */

/** Server-emitted progression message keys (ProgressionMessageKeys). */
export const PROGRESSION_MESSAGE_KEYS = {
	awaitingNextChapter: 'progression.awaitingNextChapter',
	sequenceComplete: 'progression.sequenceComplete',
	paused: 'progression.paused'
} as const;

/** Server-emitted reminder message keys (ReminderMessageKeys, one per ReminderKinds). */
export const REMINDER_MESSAGE_KEYS = {
	wishesPending: 'reminder.wishesPending',
	proposalPending: 'reminder.proposalPending',
	finishPending: 'reminder.finishPending'
} as const;

/** Participant-visible progression state codes (ProgressionStates). */
export const PROGRESSION_STATES = {
	inProgress: 'inProgress',
	awaitingNext: 'awaitingNext',
	sequenceComplete: 'sequenceComplete',
	paused: 'paused',
	ended: 'ended'
} as const;

/**
 * Maps a server `messageKey` to the localized i18n key for a progression state.
 * Any unknown or missing key falls back to the neutral generic line.
 */
export function progressionTextKey(messageKey: string | null | undefined): string {
	if (
		messageKey === PROGRESSION_MESSAGE_KEYS.awaitingNextChapter ||
		messageKey === PROGRESSION_MESSAGE_KEYS.sequenceComplete ||
		messageKey === PROGRESSION_MESSAGE_KEYS.paused
	) {
		return messageKey;
	}
	return 'progression.generic';
}

/**
 * Maps a reminder delivery (`kind` + server `messageKey`) to the localized i18n key.
 * The kind is preferred because the server validates it; the key must agree — any
 * unknown kind/key combination renders the neutral generic reminder line.
 */
export function reminderTextKey(kind: string, messageKey: string | null | undefined): string {
	const expected: Record<string, string> = {
		wishesPending: REMINDER_MESSAGE_KEYS.wishesPending,
		proposalPending: REMINDER_MESSAGE_KEYS.proposalPending,
		finishPending: REMINDER_MESSAGE_KEYS.finishPending
	};
	if (expected[kind] && expected[kind] === messageKey) return expected[kind] as string;
	return 'reminder.generic';
}

/** Quiet hours are participant-local wall clock "HH:mm" strings (FR-205). */
const QUIET_TIME_PATTERN = /^([01]\d|2[0-3]):[0-5]\d$/;

export function isValidQuietTime(value: string | null | undefined): boolean {
	return typeof value === 'string' && QUIET_TIME_PATTERN.test(value);
}

/** Quiet hours are optional but must come as a pair (server rule in ProgressionService). */
export function quietHoursPairValid(
	start: string | null | undefined,
	end: string | null | undefined
): boolean {
	const hasStart = typeof start === 'string' && start.length > 0;
	const hasEnd = typeof end === 'string' && end.length > 0;
	if (hasStart !== hasEnd) return false;
	if (!hasStart) return true;
	return isValidQuietTime(start) && isValidQuietTime(end);
}

/** Minimal curated fallback for environments without `Intl.supportedValuesOf`. */
const FALLBACK_TIME_ZONES: readonly string[] = [
	'UTC',
	'Europe/Moscow',
	'Europe/Kaliningrad',
	'Europe/Samara',
	'Europe/Berlin',
	'Europe/London',
	'Asia/Almaty',
	'Asia/Tbilisi',
	'America/New_York',
	'America/Los_Angeles'
];

/** IANA zones offered by the picker (no new dependency; standard Intl list). */
export function supportedTimeZones(): readonly string[] {
	const zones = (
		Intl as typeof Intl & { supportedValuesOf?: (key: 'timeZone') => string[] }
	).supportedValuesOf;
	if (typeof zones !== 'function') return FALLBACK_TIME_ZONES;
	const list = zones.call(Intl, 'timeZone');
	return list.length > 0 ? list : FALLBACK_TIME_ZONES;
}

/** Best-effort participant-local default, e.g. to prefill the picker. */
export function browserTimeZone(): string | null {
	try {
		const zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
		return typeof zone === 'string' && zone.length > 0 ? zone : null;
	} catch {
		return null;
	}
}

/**
 * Maps a 400 problem from PUT /api/reminders/settings to a stable localized key.
 * The server keeps one Validation problem type, so the English `detail` text is the only
 * discriminator; anything unrecognized maps to the neutral validation line (FR-212).
 */
export function reminderSettingsErrorKey(detail: string | null | undefined): string {
	const text = (detail ?? '').toLowerCase();
	if (text.includes('time zone')) return 'reminderSettings.errorZone';
	if (text.includes('quiet hours')) return 'reminderSettings.errorQuiet';
	return 'reminderSettings.errorValidation';
}
