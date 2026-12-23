namespace DuoVita.Application;

/// <summary>
/// #53 progression configuration. The curated sequence itself lives as approved DATA rows in the
/// migrations schema (FR-202: successors are configured, never coded); this option only names the
/// sequence the transition engine selects from and caps its size.
/// </summary>
public sealed class ProgressionOptions
{
		public const string SectionName = "Progression";

		public string DefaultSequenceId { get; set; } = "core-v1";

		/// <summary>Defence against a misconfigured sequence: a pair never advances past this position.</summary>
		public int MaxSequenceEntries { get; set; } = 16;
}

/// <summary>
/// #53 reminder scanner configuration. The scanner is a deterministic durable job: it reads all
/// decisions from persisted state and never keeps authoritative state in memory (FR-203).
/// </summary>
public sealed class ReminderOptions
{
		public const string SectionName = "Reminders";

		/// <summary>Masters the switch: false disables the scanner grain and its bootstrap entirely.</summary>
		public bool Enabled { get; set; } = true;

		/// <summary>How often the durable scan runs (Orleans reminder period; the minimum is 1 minute).</summary>
		public TimeSpan ScanInterval { get; set; } = TimeSpan.FromMinutes(1);

		/// <summary>Delay between a pending action appearing and its reminder becoming due.</summary>
		public TimeSpan DeliveryDelay { get; set; } = TimeSpan.Zero;

		/// <summary>Frequency cap per participant per pending item (FR-206).</summary>
		public int CapPerPendingItem { get; set; } = 1;

		/// <summary>Overdue scan intervals that count as a consolidated catch-up backlog (FR-206).</summary>
		public int ConsolidationIntervals { get; set; } = 10;

		/// <summary>How long delivered/suppressed/cancelled rows are kept before retention may prune them.</summary>
		public int RetentionDays { get; set; } = 90;

		/// <summary>Maximum schedules considered per scan tick.</summary>
		public int BatchSize { get; set; } = 200;
}
