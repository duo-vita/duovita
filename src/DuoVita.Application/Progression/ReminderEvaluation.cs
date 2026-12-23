namespace DuoVita.Application;

/// <summary>All inputs the delivery decision needs; every value comes from persisted state.</summary>
public sealed record ReminderCandidate(
		Guid ScheduleId,
		string PairKey,
		string ChapterId,
		string PendingItemId,
		string Kind,
		string ParticipantUserName,
		bool OptIn,
		string? IanaTimeZone,
		int? QuietStartMinutes,
		int? QuietEndMinutes,
		int DeliveryAttempts,
		int CapPerPendingItem,
		string PairStatus,
		bool ContactPrevented,
		DateTimeOffset DueUtc)
{
		public bool HasQuietHours => QuietStartMinutes is not null && QuietEndMinutes is not null;
}

public enum ReminderAction
{
		/// <summary>Deliver exactly once (claim + in-app item + outbox event in one transaction).</summary>
		Deliver,

		/// <summary>Keep pending with a new effective due instant (quiet hours or pause).</summary>
		Defer,

		/// <summary>Terminal suppression for this schedule row (cap reached).</summary>
		Suppress,

		/// <summary>Nothing to do this tick; the schedule stays pending (opt-out, invalid configuration).</summary>
		Skip,
}

public sealed record ReminderDecision(
		ReminderAction Action,
		DateTimeOffset? NextDueUtc,
		string Reason,
		string? MessageKey = null)
{
		public static ReminderDecision Deliver(string messageKey) => new(ReminderAction.Deliver, null, "due", messageKey);

		public static ReminderDecision Defer(DateTimeOffset nextDueUtc, string reason) =>
				new(ReminderAction.Defer, nextDueUtc, reason, null);

		public static ReminderDecision Suppress(string reason) => new(ReminderAction.Suppress, null, reason, null);

		public static ReminderDecision Skip(string reason) => new(ReminderAction.Skip, null, reason, null);
}

/// <summary>
/// FR-204/205/206/207 delivery decision as a pure function over persisted state: contact
/// prevention and opt-out stop or skip delivery, pause and quiet hours defer (never drop), the
/// frequency cap suppresses, and everything else delivers exactly once. Ordered checks make the
/// outcome deterministic for any interleaving of setting and pair-state changes.
/// </summary>
public static class ReminderEvaluation
{
		public static ReminderDecision Evaluate(ReminderCandidate candidate, DateTimeOffset nowUtc)
		{
				// FR-207: terminal contact prevention (#52) stops all future reminders for the pair.
				if (candidate.ContactPrevented)
				{
						return ReminderDecision.Suppress(ReminderSuppressionReasons.ContactPrevented);
				}

				// FR-204: reminders are strictly opt-in; the default (unset settings) is off.
				if (!candidate.OptIn)
				{
						return ReminderDecision.Skip(ReminderSuppressionReasons.OptOut);
				}

				if (string.IsNullOrWhiteSpace(candidate.IanaTimeZone))
				{
						return ReminderDecision.Skip(ReminderSuppressionReasons.NoTimeZone);
				}

				if (!QuietHours.IsValidTimeZone(candidate.IanaTimeZone))
				{
						return ReminderDecision.Skip(ReminderSuppressionReasons.InvalidTimeZone);
				}

				// FR-207: suspend during pause, resume on unpause — defer past the pause instead of dropping.
				if (string.Equals(candidate.PairStatus, ProgressionStates.Paused, StringComparison.Ordinal))
				{
						return ReminderDecision.Defer(
								nowUtc.Add(TimeSpan.FromMinutes(30)),
								ReminderSuppressionReasons.PairPaused);
				}

				// FR-206: the configured frequency cap per pending item suppresses further deliveries.
				if (candidate.DeliveryAttempts >= Math.Max(1, candidate.CapPerPendingItem))
				{
						return ReminderDecision.Suppress(ReminderSuppressionReasons.CapReached);
				}

				if (candidate.DueUtc > nowUtc)
				{
						return ReminderDecision.Defer(candidate.DueUtc, "not_due_yet");
				}

				if (candidate.HasQuietHours &&
						QuietHours.IsInside(
								candidate.DueUtc,
								candidate.IanaTimeZone,
								candidate.QuietStartMinutes!.Value,
								candidate.QuietEndMinutes!.Value))
				{
						// FR-205: defer (not drop) to the next allowed instant; UTC-stored deadline unchanged.
						var nextAllowed = QuietHours.NextAllowedUtc(
								candidate.DueUtc,
								candidate.IanaTimeZone,
								candidate.QuietStartMinutes.Value,
								candidate.QuietEndMinutes.Value) ?? nowUtc;
						return ReminderDecision.Defer(nextAllowed, ReminderSuppressionReasons.QuietHours);
				}

				return ReminderDecision.Deliver(ReminderMessageKeys.ForKind(candidate.Kind));
		}
}
