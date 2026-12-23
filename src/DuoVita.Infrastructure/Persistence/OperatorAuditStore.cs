using DuoVita.Application;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>EF implementation of the append-only operator audit trail (FR-110).</summary>
public sealed class OperatorAuditStore(DuoVitaDbContext dbContext) : IOperatorAuditStore
{
		public async Task RecordAsync(OperatorAuditEntry entry, CancellationToken cancellationToken)
		{
				dbContext.OperatorAuditEntries.Add(new OperatorAuditEntryEntity
				{
						AuditEntryId = entry.AuditEntryId,
						ActorUserName = entry.ActorUserName,
						Action = entry.Action,
						SubjectId = entry.SubjectId,
						CreatedAtUtc = entry.CreatedAtUtc,
				});
				await dbContext.SaveChangesAsync(cancellationToken);
				dbContext.ChangeTracker.Clear();
		}

		public async Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
				string? subjectId,
				int take,
				CancellationToken cancellationToken)
		{
				var query = dbContext.OperatorAuditEntries.AsNoTracking().AsQueryable();
				if (!string.IsNullOrWhiteSpace(subjectId))
				{
						query = query.Where(entry => entry.SubjectId == subjectId);
				}

				var entries = await query
						.OrderByDescending(entry => entry.CreatedAtUtc)
						.ThenByDescending(entry => entry.AuditEntryId)
						.Take(Math.Clamp(take, 1, 200))
						.ToListAsync(cancellationToken);
				return entries
						.Select(entry => new OperatorAuditEntry(
								entry.AuditEntryId,
								entry.ActorUserName,
								entry.Action,
								entry.SubjectId,
								entry.CreatedAtUtc))
						.ToList();
		}
}
