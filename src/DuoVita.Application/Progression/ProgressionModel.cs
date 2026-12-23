namespace DuoVita.Application;

/// <summary>
/// Versioned snapshot of one approved scenario sequence (FR-202, FR-209). Rows are approved data;
/// entry snapshot hashes use the same canonical SHA-256 validation as Feature 002 scenario
/// definitions. Neutral states carry a message KEY, never server-authored content (FR-208).
/// </summary>
public sealed record ScenarioSequenceSnapshot(
		string SequenceId,
		int Version,
		IReadOnlyList<ScenarioSequenceEntrySnapshot> Entries);

public sealed record ScenarioSequenceEntrySnapshot(
		int Position,
		string ScenarioDefinitionId,
		int ScenarioDefinitionVersion,
		string SnapshotHash);

/// <summary>Progress state derived from persisted transitions plus the current pair status.</summary>
public sealed record PairProgressSnapshot(
		string PairKey,
		string SequenceId,
		int SequenceVersion,
		int NextPosition,
		string? CurrentChapterId,
		string Status);

/// <summary>
/// Deterministic decision of the transition engine. <see cref="NextScenarioDefinitionId"/> is null
/// exactly when the sequence is exhausted and the neutral sequence-complete state applies (FR-202).
/// </summary>
public sealed record TransitionPlan(
		string PairKey,
		string SequenceId,
		int SequenceVersion,
		string FromChapterId,
		string FromScenarioDefinitionId,
		int NextPosition,
		string? NextScenarioDefinitionId,
		string ResultState)
{
		/// <summary>A successor entry exists and becomes the authoritative next step.</summary>
		public const string AdvancedState = "advanced";

		/// <summary>The curated sequence is exhausted: neutral localized state, no invented content.</summary>
		public const string SequenceCompleteState = "sequenceComplete";
}

/// <summary>Stable participant-visible progression state codes (client-localized RU/EN, FR-212).</summary>
public static class ProgressionStates
{
		public const string InProgress = "inProgress";
		public const string AwaitingNext = "awaitingNext";
		public const string SequenceComplete = "sequenceComplete";
		public const string Paused = "paused";
		public const string Ended = "ended";
}

/// <summary>Localization keys rendered by the client. The server never ships reminder/progression copy.</summary>
public static class ProgressionMessageKeys
{
		public const string AwaitingNextChapter = "progression.awaitingNextChapter";
		public const string SequenceComplete = "progression.sequenceComplete";
		public const string Paused = "progression.paused";
}

/// <summary>Reminder kind codes. Each maps to an approved localization key rendered in-app (FR-210).</summary>
public static class ReminderKinds
{
		public const string WishesPending = "wishesPending";
		public const string ProposalPending = "proposalPending";
		public const string FinishPending = "finishPending";

		public static readonly IReadOnlyList<string> All = [WishesPending, ProposalPending, FinishPending];
}

/// <summary>Localization keys per reminder kind; rendered by the client with explicit system identity.</summary>
public static class ReminderMessageKeys
{
		public const string WishesPending = "reminder.wishesPending";
		public const string ProposalPending = "reminder.proposalPending";
		public const string FinishPending = "reminder.finishPending";

		public static string ForKind(string kind) => kind switch
		{
				ReminderKinds.WishesPending => WishesPending,
				ReminderKinds.ProposalPending => ProposalPending,
				ReminderKinds.FinishPending => FinishPending,
				_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown reminder kind."),
		};
}

/// <summary>Schedule row states (FR-205/206/207 outcomes).</summary>
public static class ReminderStates
{
		public const string Pending = "pending";
		public const string Delivered = "delivered";
		public const string Suppressed = "suppressed";
		public const string Cancelled = "cancelled";
}

/// <summary>Why a schedule did not deliver. Structured log/detail only; never participant copy.</summary>
public static class ReminderSuppressionReasons
{
		public const string OptOut = "opt_out";
		public const string ContactPrevented = "contact_prevented";
		public const string PairPaused = "pair_paused";
		public const string QuietHours = "quiet_hours";
		public const string CapReached = "cap_reached";
		public const string NoTimeZone = "no_time_zone";
		public const string InvalidTimeZone = "invalid_time_zone";
		public const string Resolved = "resolved";
}
