using DuoVita.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DuoVita.Application;

/// <summary>The caller's pair membership context used to resolve progression state.</summary>
public sealed record PairMembershipRow(
		string PairKey,
		string ChapterId,
		string Lifecycle,
		bool ContactPrevented);

/// <summary>Authoritative progression projection for GET /api/progress (strict membership predicate).</summary>
public sealed record ProgressionView(
		string PairKey,
		string SequenceId,
		int SequenceVersion,
		string State,
		string MessageKey,
		string? CurrentChapterId,
		string? CompletedChapterId,
		string? NextScenarioDefinitionId,
		int? NextPosition,
		DateTimeOffset? LastTransitionAtUtc);

/// <summary>Read-only progression projections. Read paths re-check the strict membership predicate;
/// nothing here mutates world state, whose single durable writer remains the world grain.</summary>
public interface IProgressionReadModel
{
		/// <summary>
		/// The caller's pair context from a live or completed chapter they actively belong to, or null
		/// for outsiders, stale-consent members and exited participants.
		/// </summary>
		Task<PairMembershipRow?> GetCallerPairAsync(string userName, CancellationToken cancellationToken);

		Task<ReminderSettingsRecord?> GetSettingsAsync(string userName, CancellationToken cancellationToken);

		Task<IReadOnlyList<ReminderDeliveryRecord>> ListDeliveriesAsync(string userName, int take, CancellationToken cancellationToken);
}

/// <summary>
/// #53 application service: derives the authoritative progression view from persisted state and
/// validates reminder settings (opt-in with an IANA zone, optional quiet hours, FR-204/205).
/// Localization stays on the client: the API returns state and message KEYS only (FR-208).
/// </summary>
public sealed class ProgressionService(
		IProgressionStore progressionStore,
		IProgressionReadModel progressionReadModel,
		IOptions<ProgressionOptions> progressionOptions,
		IMeasurementStore measurementStore,
		ILogger<ProgressionService> logger)
{
		public async Task<ProgressionView?> GetProgressAsync(string userName, CancellationToken cancellationToken)
		{
				var pair = await progressionReadModel.GetCallerPairAsync(userName, cancellationToken);
				if (pair is null)
				{
						return null;
				}

				var sequence = await progressionStore.LoadLatestSequenceAsync(cancellationToken);
				var pairStatus = await progressionStore.GetPairStatusAsync(pair.PairKey, cancellationToken);
				var transition = await progressionStore.GetLatestTransitionAsync(pair.PairKey, cancellationToken);

				var state = BuildState(pair, pairStatus?.Status, transition);
				var messageKey = state switch
				{
						ProgressionStates.AwaitingNext => ProgressionMessageKeys.AwaitingNextChapter,
						ProgressionStates.SequenceComplete => ProgressionMessageKeys.SequenceComplete,
						ProgressionStates.Paused => ProgressionMessageKeys.Paused,
						_ => ProgressionMessageKeys.AwaitingNextChapter,
				};

				return new ProgressionView(
						pair.PairKey,
						sequence?.SequenceId ?? progressionOptions.Value.DefaultSequenceId,
						sequence?.Version ?? 1,
						state,
						messageKey,
						pair.ChapterId,
						transition?.FromChapterId,
						transition?.NextScenarioDefinitionId,
						transition?.NextPosition,
						transition?.CreatedAtUtc);
		}

		public Task<ReminderSettingsRecord> GetReminderSettingsAsync(string userName, CancellationToken cancellationToken) =>
				progressionStore.GetSettingsAsync(userName, cancellationToken);

		/// <summary>
		/// Persists reminder settings. Validation: opt-in requires a valid IANA zone; quiet hours are
		/// optional "HH:mm" wall-clock values in that zone. Invalid input throws DomainException
		/// (mapped to 400 by the API error handlers).
		/// </summary>
		public async Task<ReminderSettingsRecord> SaveReminderSettingsAsync(
				string userName,
				bool optIn,
				string? ianaTimeZone,
				string? quietStart,
				string? quietEnd,
				CancellationToken cancellationToken)
		{
				var zone = NormalizeOptional(ianaTimeZone);
				var quietStartMinutes = QuietHours.ParseWallClockMinutes(quietStart);
				var quietEndMinutes = QuietHours.ParseWallClockMinutes(quietEnd);

				if ((quietStart is not null && quietStartMinutes is null) ||
						(quietEnd is not null && quietEndMinutes is null))
				{
						throw new DomainException(DomainErrorCode.Validation, "Quiet hours must use the HH:mm format.");
				}

				if (quietStartMinutes is not null ^ quietEndMinutes is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "Quiet hours require both start and end.");
				}

				if (optIn && !QuietHours.IsValidTimeZone(zone))
				{
						throw new DomainException(DomainErrorCode.Validation, "Opting in requires a valid IANA time zone.");
				}

				if (!optIn && zone is not null && !QuietHours.IsValidTimeZone(zone))
				{
						throw new DomainException(DomainErrorCode.Validation, "ianaTimeZone must be a valid IANA time zone.");
				}

				var existing = await progressionStore.GetSettingsAsync(userName, cancellationToken);
				var settings = new ReminderSettingsRecord(
						userName,
						optIn,
						zone,
						quietStartMinutes,
						quietEndMinutes,
						Math.Max(1, existing.CapPerPendingItem),
						DateTimeOffset.UtcNow);

				var saved = await progressionStore.SaveSettingsAsync(settings, cancellationToken);

				// #54: an actual opt-in change is one reminder_opt_in_changed vocabulary event with a
				// pseudonymous participant reference. Measurement must never break the settings flow:
				// a failed emission is logged and skipped (FR-303).
				if (existing.OptIn != optIn)
				{
						await EmitReminderOptInEventAsync(userName, optIn, saved.UpdatedAtUtc, cancellationToken);
				}

				return saved;
		}

		private async Task EmitReminderOptInEventAsync(
				string userName,
				bool optIn,
				DateTimeOffset occurredAtUtc,
				CancellationToken cancellationToken)
		{
				// FR-304: the synthetic identity must never appear in any persisted column — the
				// pseudonymous reference is used for the participantRef AND the idempotency key, so
				// uniqueness (one event per actual change) stays intact without leaking the name.
				var participantRef = PseudonymousParticipantRef.For(userName);
				try
				{
						await measurementStore.RecordEventAsync(
								new ProductEventDraft(
										Guid.NewGuid(),
										$"reminder-opt-in:{participantRef}:{occurredAtUtc.UtcTicks}",
										null,
										ProductEventNames.ReminderOptInChanged,
										participantRef,
										occurredAtUtc,
										ProductEventVocabulary.SerializePayload(
												ProductEventNames.ReminderOptInChanged,
												new Dictionary<string, string>(StringComparer.Ordinal)
												{
														["participantRef"] = participantRef,
														["optIn"] = optIn ? "true" : "false",
												})),
								cancellationToken);
				}
				catch (Exception exception) when (exception is not OperationCanceledException)
				{
						logger.LogWarning(
								exception,
								"reminder_opt_in_changed emission failed for a pseudonymous participant; measurement skipped");
				}
		}

		public Task<IReadOnlyList<ReminderDeliveryRecord>> ListReminderDeliveriesAsync(
				string userName,
				int take,
				CancellationToken cancellationToken) =>
				progressionReadModel.ListDeliveriesAsync(userName, take, cancellationToken);

		private static string BuildState(
				PairMembershipRow pair,
				string? pairStatus,
				PairTransitionRecord? transition)
		{
				if (pair.ContactPrevented ||
						string.Equals(pair.Lifecycle, "ended", StringComparison.Ordinal))
				{
						return ProgressionStates.Ended;
				}

				if (string.Equals(pairStatus, ProgressionStates.Paused, StringComparison.Ordinal))
				{
						return ProgressionStates.Paused;
				}

				if (transition is null)
				{
						return ProgressionStates.InProgress;
				}

				return transition.ResultState == TransitionPlan.SequenceCompleteState
						? ProgressionStates.SequenceComplete
						: ProgressionStates.AwaitingNext;
		}

		private static string? NormalizeOptional(string? value)
		{
				var trimmed = value?.Trim();
				return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
		}
}
