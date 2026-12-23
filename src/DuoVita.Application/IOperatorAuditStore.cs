namespace DuoVita.Application;

/// <summary>
/// Append-only operator audit trail for the moderation surface (FR-110): every evidence access and
/// report resolution is recorded. Entries carry ids only, never message content.
/// </summary>
public interface IOperatorAuditStore
{
		Task RecordAsync(OperatorAuditEntry entry, CancellationToken cancellationToken);

		/// <summary>Recent entries, newest first; subjectId filters when provided.</summary>
		Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
				string? subjectId,
				int take,
				CancellationToken cancellationToken);
}

/// <summary>Retention port for chapter communication (FR-111). Implemented in infrastructure.</summary>
public interface IChapterCommunicationRetention
{
		/// <summary>
		/// Removes message content past the retention window and operator audit entries past their
		/// window. Resolved reports keep their minimal record; a report whose referenced messages are
		/// gone presents the "content no longer retained" marker at evidence read time.
		/// </summary>
		Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
