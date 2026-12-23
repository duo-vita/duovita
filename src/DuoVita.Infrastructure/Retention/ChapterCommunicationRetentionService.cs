using System.Text.Json;
using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DuoVita.Infrastructure.Retention;

/// <summary>
/// Retention sweep for chapter communication (FR-111): removes message content and operator audit
/// entries past their configured windows. Reports keep their minimal record; the evidence surface
/// presents the "content no longer retained" marker once referenced messages are removed.
/// </summary>
public sealed class ChapterCommunicationRetentionService(
		DuoVitaDbContext dbContext,
		IOptions<ChapterCommunicationOptions> options,
		ILogger<ChapterCommunicationRetentionService> logger) : IChapterCommunicationRetention
{
		private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

		public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
		{
				// FR-111: evidence referenced by an UNRESOLVED report is retained until the report is
				// resolved, regardless of the message retention window. Evidence of a RESOLVED report is
				// deleted once ResolvedReportEvidenceDays have elapsed since resolution.
				var reports = await dbContext.ChapterReports
						.AsNoTracking()
						.Where(report => report.MessageIdsJson != "[]")
						.Select(report => new { report.Status, report.ResolvedAtUtc, report.MessageIdsJson })
						.ToListAsync(cancellationToken);

				var evidenceWindowCutoff = now.AddDays(-options.Value.ResolvedReportEvidenceDays);
				var keepIds = new HashSet<Guid>();
				var expiredEvidenceIds = new HashSet<Guid>();
				foreach (var report in reports)
				{
						var ids = ParseMessageIds(report.MessageIdsJson);
						var unresolved = string.Equals(report.Status, "submitted", StringComparison.Ordinal);
						var resolvedWithinWindow =
								string.Equals(report.Status, "resolved", StringComparison.Ordinal) &&
								report.ResolvedAtUtc is not null &&
								report.ResolvedAtUtc >= evidenceWindowCutoff;
						if (unresolved || resolvedWithinWindow)
						{
								keepIds.UnionWith(ids);
						}
						else if (string.Equals(report.Status, "resolved", StringComparison.Ordinal) &&
										 report.ResolvedAtUtc is not null &&
										 report.ResolvedAtUtc < evidenceWindowCutoff)
						{
								expiredEvidenceIds.UnionWith(ids);
						}
				}

				var messageCutoff = now.AddDays(-options.Value.MessageRetentionDays);
				var removedMessages = await dbContext.ChapterMessages
						.Where(message =>
								!keepIds.Contains(message.MessageId) &&
								(message.CreatedAtUtc < messageCutoff || expiredEvidenceIds.Contains(message.MessageId)))
						.ExecuteDeleteAsync(cancellationToken);

				var removedAuditEntries = await dbContext.OperatorAuditEntries
						.Where(entry => entry.CreatedAtUtc < now.AddDays(-options.Value.OperatorAuditRetentionDays))
						.ExecuteDeleteAsync(cancellationToken);

				// Reports keep their minimal record in both paths; the evidence surface presents the
				// "content no longer retained" marker once referenced messages are removed.
				if (removedMessages > 0 || removedAuditEntries > 0)
				{
						logger.LogInformation(
								"Chapter communication retention removed {Messages} messages and {AuditEntries} audit entries",
								removedMessages,
								removedAuditEntries);
				}

				return removedMessages + removedAuditEntries;
		}

		private static List<Guid> ParseMessageIds(string messageIdsJson) =>
				JsonSerializer.Deserialize<List<Guid>>(messageIdsJson, JsonOptions) ?? [];
}

/// <summary>Periodic durable host for the retention sweep; interval is server-configured.</summary>
public sealed class RetentionSweepHostedService(
		IServiceScopeFactory scopeFactory,
		IOptions<ChapterCommunicationOptions> options,
		ILogger<RetentionSweepHostedService> logger) : BackgroundService
{
		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
				var interval = TimeSpan.FromHours(Math.Max(1, options.Value.RetentionSweepIntervalHours));
				using var timer = new PeriodicTimer(interval);
				while (!stoppingToken.IsCancellationRequested)
				{
						try
						{
								if (!await timer.WaitForNextTickAsync(stoppingToken))
								{
										return;
								}

								await using var scope = scopeFactory.CreateAsyncScope();
								var retention = scope.ServiceProvider.GetRequiredService<IChapterCommunicationRetention>();
								await retention.SweepAsync(DateTimeOffset.UtcNow, stoppingToken);
						}
						catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
						{
								return;
						}
						catch (Exception exception)
						{
								// The sweep is idempotent: the next tick retries after a transient failure.
								logger.LogError(exception, "Chapter communication retention sweep failed");
						}
				}
		}
}
