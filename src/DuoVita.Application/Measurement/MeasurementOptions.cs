namespace DuoVita.Application;

/// <summary>
/// #54 server-configured measurement settings (FR-303/306/307). Retention windows are owned by
/// the server, never the client; events carry DAY granularity at most.
/// </summary>
public sealed class MeasurementOptions
{
		public const string SectionName = "Measurement";

		/// <summary>Feedback answers stay changeable this many days after the chapter completes (FR-301/302).</summary>
		public int FeedbackRetentionDays { get; set; } = 30;

		/// <summary>Product events are deleted this many days after they occurred (FR-307).</summary>
		public int EventRetentionDays { get; set; } = 90;

		/// <summary>Aggregate report cohorts smaller than this are withheld (FR-306).</summary>
		public int MinimumCohortSize { get; set; } = 5;

		/// <summary>The only approved aggregation granularity; finer timestamps never leave storage.</summary>
		public const string DayGranularity = "day";

		/// <summary>How often the durable retention sweep runs.</summary>
		public int RetentionSweepIntervalHours { get; set; } = 24;

		/// <summary>Default report window in days when the caller does not pass one.</summary>
		public int ReportWindowDays { get; set; } = 30;
}
