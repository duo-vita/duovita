import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, AlertDescription, AlertTitle, Button, Input, Label } from '@duovita/ui';
import { useReminderSettings } from '../../api/queries';
import { useSaveReminderSettings } from '../../api/mutations';
import { isApiError } from '@duovita/api-client';
import {
	browserTimeZone,
	quietHoursPairValid,
	reminderSettingsErrorKey,
	supportedTimeZones
} from '../../lib/progression';

interface FormState {
	optIn: boolean;
	ianaTimeZone: string;
	quietStart: string;
	quietEnd: string;
}

/**
 * Feature #53 (T012, FR-204/205/212): the opt-in reminder settings surface.
 *
 * - The toggle reflects the server default (off for a fresh participant) and the copy stays
 *   neutral: turning reminders off is presented as a normal setting, never as a failure.
 * - The IANA zone uses the standard `Intl.supportedValuesOf('timeZone')` list (no new
 *   dependency); quiet hours are participant-local wall-clock `HH:mm` pairs.
 * - Local pre-validation mirrors the server rules; a 400 from the server is mapped through
 *   reminderSettingsErrorKey to a neutral localized line (raw server detail stays technical).
 */
export function ReminderSettingsForm() {
	const { t } = useTranslation();
	const settings = useReminderSettings();
	const save = useSaveReminderSettings();
	const [form, setForm] = useState<FormState | null>(null);
	const [zoneTouched, setZoneTouched] = useState(false);

	useEffect(() => {
		if (!settings.data || form) return;
		setForm({
			optIn: settings.data.optIn,
			ianaTimeZone:
				settings.data.ianaTimeZone ?? (settings.data.optIn ? (browserTimeZone() ?? 'UTC') : ''),
			quietStart: settings.data.quietStart ?? '',
			quietEnd: settings.data.quietEnd ?? ''
		});
	}, [settings.data, form]);

	const update = (patch: Partial<FormState>): void => {
		setForm((current) => (current ? { ...current, ...patch } : current));
	};

	const localZoneError =
		form?.optIn && form.ianaTimeZone.trim().length === 0 ? 'reminderSettings.errorZone' : null;
	const localQuietError =
		form && !quietHoursPairValid(form.quietStart, form.quietEnd)
			? 'reminderSettings.errorQuiet'
			: null;

	const serverErrorKey = save.isError
		? reminderSettingsErrorKey(isApiError(save.error) ? save.error.problem?.detail : null)
		: null;

	const canSubmit = Boolean(form) && !localZoneError && !localQuietError && !save.isPending;

	const submit = (): void => {
		if (!form) return;
		save.mutate({
			optIn: form.optIn,
			ianaTimeZone: form.ianaTimeZone.trim() ? form.ianaTimeZone.trim() : null,
			quietStart: form.quietStart ? form.quietStart : null,
			quietEnd: form.quietEnd ? form.quietEnd : null
		});
	};

	if (settings.isPending || !form) {
		return <p className="text-sm text-(--color-ink-muted)">{t('app.loading')}</p>;
	}

	if (settings.isError) {
		return (
			<Alert tone="danger">
				<AlertTitle>{t('reminderSettings.errorGeneric')}</AlertTitle>
			</Alert>
		);
	}

	const savedSuccessfully = save.isSuccess;
	const savedWhileOff = savedSuccessfully && !form.optIn;

	return (
		<form
			className="grid gap-5"
			onSubmit={(event) => {
				event.preventDefault();
				submit();
			}}
			data-testid="reminder-settings-form"
		>

			<div className="grid gap-2">
				<div className="flex items-center gap-3">
					<input
						id="reminder-opt-in"
						type="checkbox"
						className="size-5 accent-(--color-brand)"
						checked={form.optIn}
						onChange={(event) => {
							const nextOptIn = event.target.checked;
							setZoneTouched(false);
							update({
								optIn: nextOptIn,
								// A first opt-in needs a zone; prefill with the participant's local one.
								ianaTimeZone:
									form.ianaTimeZone || (nextOptIn ? (browserTimeZone() ?? 'UTC') : '')
							});
						}}
					/>
					<Label htmlFor="reminder-opt-in">{t('reminderSettings.optInLabel')}</Label>
				</div>
				<p className="max-w-2xl text-xs text-(--color-ink-muted)">
					{t('reminderSettings.optInHint')}
				</p>
			</div>

			{form.optIn ? (
				<>
					<div className="grid gap-2">
						<Label htmlFor="reminder-time-zone">{t('reminderSettings.timeZoneLabel')}</Label>
						<select
							id="reminder-time-zone"
							className="min-h-11 rounded-(--radius-md) border border-(--color-line) bg-(--color-surface) px-3 text-sm text-(--color-ink) focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-(--color-focus)"
							value={form.ianaTimeZone}
							onChange={(event) => {
								setZoneTouched(true);
								update({ ianaTimeZone: event.target.value });
							}}
							onBlur={() => setZoneTouched(true)}
						>
							<option value="">{t('reminderSettings.timeZonePlaceholder')}</option>
							{supportedTimeZones().map((zone) => (
								<option key={zone} value={zone}>
									{zone}
								</option>
							))}
						</select>
						<p className="text-xs text-(--color-ink-muted)">{t('reminderSettings.timeZoneHint')}</p>
						{localZoneError && zoneTouched ? (
							<p role="alert" className="text-sm text-(--color-danger)">
								{t(localZoneError)}
							</p>
						) : null}
					</div>

					<div className="grid gap-2">
						<div className="flex flex-wrap gap-4">
							<div className="grid gap-1">
								<Label htmlFor="reminder-quiet-start">{t('reminderSettings.quietStartLabel')}</Label>
								<Input
									id="reminder-quiet-start"
									type="time"
									value={form.quietStart}
									onChange={(event) => update({ quietStart: event.target.value })}
								/>
							</div>
							<div className="grid gap-1">
								<Label htmlFor="reminder-quiet-end">{t('reminderSettings.quietEndLabel')}</Label>
								<Input
									id="reminder-quiet-end"
									type="time"
									value={form.quietEnd}
									onChange={(event) => update({ quietEnd: event.target.value })}
								/>
							</div>
						</div>
						<p className="text-xs text-(--color-ink-muted)">{t('reminderSettings.quietHint')}</p>
						{localQuietError ? (
							<p role="alert" className="text-sm text-(--color-danger)">
								{t(localQuietError)}
							</p>
						) : null}
					</div>
				</>
			) : null}

			{serverErrorKey ? (
				<Alert tone="danger" role="alert">
					<AlertTitle>{t(serverErrorKey)}</AlertTitle>
					<AlertDescription>{t('reminderSettings.errorRetryHint')}</AlertDescription>
				</Alert>
			) : null}

			{savedSuccessfully ? (
				<Alert tone="success" role="status">
					<AlertTitle>{t(savedWhileOff ? 'reminderSettings.savedOff' : 'reminderSettings.saved')}</AlertTitle>
				</Alert>
			) : null}

			<div>
				<Button type="submit" disabled={!canSubmit}>
					{save.isPending ? t('reminderSettings.saving') : t('reminderSettings.save')}
				</Button>
			</div>
		</form>
	);
}
