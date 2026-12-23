using Orleans;

namespace DuoVita.GrainInterfaces;

/// <summary>
/// Durable #53 catch-up and reminder scanner. One activation per cluster (singleton key): Orleans
/// single activation plus the persisted (pairKey, fromChapterId, sequenceVersion) idempotency keys
/// guarantee one effect no matter how many hosts, restarts or reminders race (FR-203). The grain is
/// idempotent: ScanOnceAsync can be invoked any number of times by tests, bootstrap or reminders.
/// </summary>
public interface IProgressionScannerGrain : IGrainWithStringKey
{
		/// <summary>Registers the periodic Orleans reminder idempotently (safe after restarts).</summary>
		Task EnsureStartedAsync(CancellationToken cancellationToken);

		/// <summary>Runs one deterministic catch-up + reminder scan tick immediately.</summary>
		Task<ProgressionScanResult> ScanOnceAsync(CancellationToken cancellationToken);
}

/// <summary>Outcome of one scan tick; ids only, never participant content.</summary>
[GenerateSerializer]
public sealed record ProgressionScanResult(
		[property: Id(0)] int TransitionsCommitted,
		[property: Id(1)] int TransitionsAlreadyApplied,
		[property: Id(2)] int SchedulesCreated,
		[property: Id(3)] int RemindersDelivered,
		[property: Id(4)] int RemindersDeferred,
		[property: Id(5)] int RemindersSuppressed,
		[property: Id(6)] int RemindersSkipped);

public static class ProgressionScannerGrainKey
{
		/// <summary>Singleton activation key.</summary>
		public const string Singleton = "progression-scanner";
}
