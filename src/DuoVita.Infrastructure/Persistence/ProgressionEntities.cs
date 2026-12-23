using System.ComponentModel.DataAnnotations;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>Approved curated sequence header (FR-202/209): versioned data, never code.</summary>
public sealed class ScenarioSequenceEntity
{
		public string SequenceId { get; set; } = string.Empty;

		public int Version { get; set; }

		public string Status { get; set; } = "approved";

		public DateTimeOffset CreatedAtUtc { get; set; }

		public List<ScenarioSequenceEntryEntity> Entries { get; set; } = [];
}

/// <summary>
/// One ordered scenario definition of a sequence. SnapshotHash is the canonical SHA-256 of the
/// approved scenario snapshot (same validation scheme as Feature 002, FR-209).
/// </summary>
public sealed class ScenarioSequenceEntryEntity
{
		public string SequenceId { get; set; } = string.Empty;

		public int SequenceVersion { get; set; }

		public int Position { get; set; }

		public string ScenarioDefinitionId { get; set; } = string.Empty;

		public int ScenarioDefinitionVersion { get; set; }

		public string SnapshotHash { get; set; } = string.Empty;
}

/// <summary>
/// Exactly-once transition record for (pairKey, fromChapterId, sequenceVersion): the primary key
/// IS the idempotency key, so racing triggers, restarts and replays commit at most one row (FR-201).
/// </summary>
public sealed class PairTransitionEntity
{
		public string TransitionKey { get; set; } = string.Empty;

		public string PairKey { get; set; } = string.Empty;

		public string SequenceId { get; set; } = string.Empty;

		public int SequenceVersion { get; set; }

		public string FromChapterId { get; set; } = string.Empty;

		public string FromScenarioDefinitionId { get; set; } = string.Empty;

		public int NextPosition { get; set; }

		/// <summary>Null exactly when the sequence is exhausted (neutral sequence-complete state).</summary>
		public string? NextScenarioDefinitionId { get; set; }

		public string ResultState { get; set; } = string.Empty;

		public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>
/// Mutable pair-level progression status. The authoritative position is derived from
/// PairTransitions; this row only holds the pair lifecycle switch (active/paused, FR-207) used by
/// reminder suspension and progress rendering.
/// </summary>
public sealed class PairProgressEntity
{
		public string PairKey { get; set; } = string.Empty;

		public string SequenceId { get; set; } = string.Empty;

		public int SequenceVersion { get; set; }

		/// <summary>active or paused. Pause suspends reminders without dropping them (FR-207).</summary>
		public string Status { get; set; } = "active";

		public string? CurrentChapterId { get; set; }

		public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Per-participant reminder configuration. OptIn defaults to false (FR-204).</summary>
public sealed class ReminderSettingsEntity
{
		public string UserName { get; set; } = string.Empty;

		public bool OptIn { get; set; }

		public string? IanaTimeZone { get; set; }

		/// <summary>Participant-local wall-clock minutes-of-day; UTC deadlines are never shifted.</summary>
		public int? QuietStartMinutes { get; set; }

		public int? QuietEndMinutes { get; set; }

		public int CapPerPendingItem { get; set; } = 1;

		public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// Durable reminder deadline (FR-206): one pending item per participant per kind, UTC due instants,
/// idempotency key = (participant, pendingItemId, kind) enforced by a unique index.
/// </summary>
public sealed class ReminderScheduleEntity
{
		public Guid ScheduleId { get; set; }

		public string PairKey { get; set; } = string.Empty;

		public string ChapterId { get; set; } = string.Empty;

		public string PendingItemId { get; set; } = string.Empty;

		public string Kind { get; set; } = string.Empty;

		public string ParticipantUserName { get; set; } = string.Empty;

		/// <summary>UTC. Participant-local rendering and quiet-hour math happen at delivery time.</summary>
		public DateTimeOffset DueUtc { get; set; }

		/// <summary>Effective due instant after quiet-hour deferrals; the original DueUtc is preserved.</summary>
		public DateTimeOffset NextDueUtc { get; set; }

		public string State { get; set; } = "pending";

		public string? SuppressionReason { get; set; }

		public int DeliveryAttempts { get; set; }

		public DateTimeOffset CreatedAtUtc { get; set; }

		public DateTimeOffset? DeliveredAtUtc { get; set; }
}

/// <summary>Persisted in-app reminder item (FR-210). MessageKey only; content is client-localized.</summary>
public sealed class ReminderDeliveryEntity
{
		public Guid DeliveryId { get; set; }

		public string ParticipantUserName { get; set; } = string.Empty;

		public string PairKey { get; set; } = string.Empty;

		public string ChapterId { get; set; } = string.Empty;

		public string PendingItemId { get; set; } = string.Empty;

		public string Kind { get; set; } = string.Empty;

		public string MessageKey { get; set; } = string.Empty;

		public DateTimeOffset CreatedAtUtc { get; set; }
}
