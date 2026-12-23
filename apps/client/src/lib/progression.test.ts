import { describe, expect, it } from 'vitest';
import {
	PROGRESSION_MESSAGE_KEYS,
	PROGRESSION_STATES,
	REMINDER_MESSAGE_KEYS,
	progressionTextKey,
	quietHoursPairValid,
	reminderSettingsErrorKey,
	reminderTextKey,
	supportedTimeZones,
	browserTimeZone,
	isValidQuietTime
} from './progression';

describe('progression message key mapping (FR-208/212)', () => {
	it('maps every server-emitted progression key to its localized key', () => {
		expect(progressionTextKey(PROGRESSION_MESSAGE_KEYS.awaitingNextChapter)).toBe(
			'progression.awaitingNextChapter'
		);
		expect(progressionTextKey(PROGRESSION_MESSAGE_KEYS.sequenceComplete)).toBe(
			'progression.sequenceComplete'
		);
		expect(progressionTextKey(PROGRESSION_MESSAGE_KEYS.paused)).toBe('progression.paused');
	});

	it('never dumps an unknown or missing key to the participant', () => {
		expect(progressionTextKey('progression.hallucinated')).toBe('progression.generic');
		expect(progressionTextKey('')).toBe('progression.generic');
		expect(progressionTextKey(null)).toBe('progression.generic');
		expect(progressionTextKey(undefined)).toBe('progression.generic');
	});

	it('maps known reminder kinds with agreeing message keys', () => {
		expect(reminderTextKey('wishesPending', REMINDER_MESSAGE_KEYS.wishesPending)).toBe(
			'reminder.wishesPending'
		);
		expect(reminderTextKey('proposalPending', REMINDER_MESSAGE_KEYS.proposalPending)).toBe(
			'reminder.proposalPending'
		);
		expect(reminderTextKey('finishPending', REMINDER_MESSAGE_KEYS.finishPending)).toBe(
			'reminder.finishPending'
		);
	});

	it('renders the neutral generic reminder for unknown kinds or key/kind disagreements', () => {
		expect(reminderTextKey('unknownKind', REMINDER_MESSAGE_KEYS.wishesPending)).toBe(
			'reminder.generic'
		);
		expect(reminderTextKey('wishesPending', 'reminder.somethingElse')).toBe('reminder.generic');
		expect(reminderTextKey('wishesPending', null)).toBe('reminder.generic');
	});
});

describe('quiet hours validation (FR-205)', () => {
	it('accepts HH:mm wall-clock pairs', () => {
		expect(isValidQuietTime('22:30')).toBe(true);
		expect(isValidQuietTime('00:00')).toBe(true);
		expect(isValidQuietTime('23:59')).toBe(true);
		expect(isValidQuietTime('24:00')).toBe(false);
		expect(isValidQuietTime('9:30')).toBe(false);
		expect(isValidQuietTime('22:5')).toBe(false);
		expect(isValidQuietTime('')).toBe(false);
		expect(isValidQuietTime(null)).toBe(false);
	});

	it('requires both bounds or none', () => {
		expect(quietHoursPairValid('22:00', '07:00')).toBe(true);
		expect(quietHoursPairValid(null, null)).toBe(true);
		expect(quietHoursPairValid('', '')).toBe(true);
		expect(quietHoursPairValid('22:00', null)).toBe(false);
		expect(quietHoursPairValid(null, '07:00')).toBe(false);
		expect(quietHoursPairValid('bad', '07:00')).toBe(false);
	});
});

describe('IANA time zone source (FR-205)', () => {
	it('offers the standard Intl zone list including the pilot zone', () => {
		const zones = supportedTimeZones();
		expect(zones.length).toBeGreaterThan(10);
		expect(zones).toContain('Europe/Moscow');
		expect(zones.every((zone) => typeof zone === 'string' && zone.length > 0)).toBe(true);
	});

	it('resolves a participant-local default zone', () => {
		expect(browserTimeZone()).toBeTruthy();
	});
});

describe('PUT settings error mapping', () => {
	it('maps invalid zone and quiet-hour details to stable localized keys', () => {
		expect(reminderSettingsErrorKey('Opting in requires a valid IANA time zone.')).toBe(
			'reminderSettings.errorZone'
		);
		expect(reminderSettingsErrorKey('ianaTimeZone must be a valid IANA time zone.')).toBe(
			'reminderSettings.errorZone'
		);
		expect(reminderSettingsErrorKey('Quiet hours must use the HH:mm format.')).toBe(
			'reminderSettings.errorQuiet'
		);
		expect(reminderSettingsErrorKey('Quiet hours require both start and end.')).toBe(
			'reminderSettings.errorQuiet'
		);
	});

	it('falls back to the neutral validation line for anything unrecognized', () => {
		expect(reminderSettingsErrorKey('Something else entirely.')).toBe(
			'reminderSettings.errorValidation'
		);
		expect(reminderSettingsErrorKey(null)).toBe('reminderSettings.errorValidation');
	});
});

describe('state codes', () => {
	it('keeps the client-side state vocabulary aligned with the server', () => {
		expect(Object.values(PROGRESSION_STATES).sort()).toEqual(
			['awaitingNext', 'ended', 'inProgress', 'paused', 'sequenceComplete'].sort()
		);
	});
});
