using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DuoVita.Infrastructure.Retention;

/// <summary>
/// Retention sweep for #54 measurement (FR-307): feedback answers past their window and product
/// events past theirs are deleted (the rows already ARE the approved minimal record — choice
/// enum, pseudonymous refs, day granularity). Orphaned rows whose chapter was deleted elsewhere
/// are removed too, so deletion never leaves dangling references.
/// </summary>
public interface IMeasurementRetention
{
		Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class MeasurementRetentionService(
		DuoVitaDbContext dbContext,
		IOptions<Application.MeasurementOptions> options,
		ILogger<MeasurementRetentionService> logger) : IMeasurementRetention
{
		public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
		{
				var removedAnswers = await dbContext.ChapterFeedbackAnswers
						.Where(answer => answer.RetentionClosesAtUtc < now)
						.ExecuteDeleteAsync(cancellationToken);

				var removedEvents = await dbContext.ProductEvents
						.Where(productEvent => productEvent.OccurredAtUtc < now.AddDays(-options.Value.EventRetentionDays))
						.ExecuteDeleteAsync(cancellationToken);

				// Chapter-deletion path: chapters whose world row no longer exists must not leave
				// measurement rows behind (FR-307, no dangling references).
				var removedOrphans = await dbContext.ProductEvents
						.Where(productEvent =>
								productEvent.ChapterId != null &&
								!dbContext.Worlds.Any(world => world.WorldId == productEvent.ChapterId))
						.ExecuteDeleteAsync(cancellationToken);
				var removedOrphanAnswers = await dbContext.ChapterFeedbackAnswers
						.Where(answer => !dbContext.Worlds.Any(world => world.WorldId == answer.ChapterId))
						.ExecuteDeleteAsync(cancellationToken);

				var removed = removedAnswers + removedEvents + removedOrphans + removedOrphanAnswers;
				if (removed > 0)
				{
						logger.LogInformation(
								"Measurement retention removed {Answers} feedback answers and {Events} product events",
								removedAnswers + removedOrphanAnswers,
								removedEvents + removedOrphans);
				}

				return removed;
		}
}

/// <summary>Periodic durable host for the measurement retention sweep; interval is server-configured.</summary>
public sealed class MeasurementRetentionSweepHostedService(
		IServiceScopeFactory scopeFactory,
		IOptions<Application.MeasurementOptions> options,
		ILogger<MeasurementRetentionSweepHostedService> logger) : BackgroundService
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
								var retention = scope.ServiceProvider.GetRequiredService<IMeasurementRetention>();
								await retention.SweepAsync(DateTimeOffset.UtcNow, stoppingToken);
						}
						catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
						{
								return;
						}
						catch (Exception exception)
						{
								// The sweep is idempotent: the next tick retries after a transient failure.
								logger.LogError(exception, "Measurement retention sweep failed");
						}
				}
		}
}
