namespace DuoVita.Contracts;

/// <summary>
/// #53 progression and reminder API payloads (feature 004). All participant-visible values are
/// state and localization KEYS; copy is rendered client-side RU/EN (FR-208, FR-212). In-app only:
/// reminders are persisted application state plus a SignalR invalidation, never email or push (FR-210).
/// </summary>
public sealed record ProgressView(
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

public sealed record ReminderSettingsView(
		bool OptIn,
		string? IanaTimeZone,
		string? QuietStart,
		string? QuietEnd,
		int CapPerPendingItem);

public sealed record SaveReminderSettingsRequest(
		bool OptIn,
		string? IanaTimeZone,
		string? QuietStart,
		string? QuietEnd);

/// <summary>One persisted in-app reminder item (FR-210).</summary>
public sealed record ReminderItemView(
		Guid DeliveryId,
		string Kind,
		string MessageKey,
		string ChapterId,
		string PendingItemId,
		DateTimeOffset CreatedAtUtc);
