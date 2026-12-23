namespace DuoVita.Contracts;

/// <summary>
/// #54 approved post-completion feedback choice set (FR-301). Exactly three values exist; "skip"
/// is a valid request value that intentionally stores NO answer row (skipping is absence).
/// </summary>
public static class ChapterFeedbackChoices
{
		public const string AnotherChapter = "another_chapter";
		public const string NotNow = "not_now";
		public const string Skip = "skip";

		public static readonly IReadOnlyList<string> All = [AnotherChapter, NotNow, Skip];
}

/// <summary>Neutral state keys of the feedback acknowledgement; copy is rendered client-side RU/EN (FR-309).</summary>
public static class ChapterFeedbackAckStates
{
		public const string Recorded = "recorded";
		public const string Changed = "changed";
		public const string Skipped = "skipped";
}

/// <summary>Body of PUT /api/chapters/{chapterId}/feedback. Exactly one approved choice.</summary>
public sealed record SubmitChapterFeedbackRequest(string Choice);

/// <summary>
/// Participant-visible acknowledgement. The partner's answer is never readable: no GET endpoint
/// exposes answers at person level (FR-302, proven by contract tests).
/// </summary>
public sealed record ChapterFeedbackAckView(
		string ChapterId,
		string Choice,
		string State,
		DateTimeOffset? SubmittedAtUtc);

/// <summary>
/// #54 aggregate pilot report (FR-306): counts and distributions per event per DAY only. No
/// person-level rows, no free text, no comparisons or rankings (FR-308). Cohorts below the
/// configured minimum are withheld.
/// </summary>
public sealed record PilotReportView(
		DateOnly FromDay,
		DateOnly ToDay,
		int CohortSize,
		int MinimumCohortSize,
		bool BelowMinimumCohort,
		IReadOnlyList<PilotReportEventCountView> Events,
		IReadOnlyList<PilotReportChoiceCountView> FeedbackChoices);

/// <summary>One (event name, day) aggregate count.</summary>
public sealed record PilotReportEventCountView(string EventName, DateOnly Day, int Count);

/// <summary>Approved-choice distribution of the feedback_submitted event.</summary>
public sealed record PilotReportChoiceCountView(string Choice, int Count);
