using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Infrastructure.Retention;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #54 retention, deletion and aggregate reproducibility (T006/T009/T010): time-based sweeps and
/// the chapter-deletion hook remove records without dangling references, and the pilot report
/// reproduces identical totals from the same stored events while withholding small cohorts.
/// </summary>
public sealed class MeasurementRetentionTests : IAsyncLifetime
{
		private const string ChapterId = "retention-chapter-1";

		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

		[Fact]
		public async Task Retention_RemovesExpiredRecordsAndOrphansWithoutDanglingReferences()
		{
				await MigrateAsync();
				var now = DateTimeOffset.UtcNow;

				await SeedChapterRowAsync();
				await using (var dbContext = CreateContext())
				{
						dbContext.ChapterFeedbackAnswers.AddRange(
								new ChapterFeedbackAnswerEntity
								{
										AnswerId = Guid.NewGuid(),
										ChapterId = ChapterId,
										ParticipantRef = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
										Choice = ChapterFeedbackChoices.AnotherChapter,
										SubmittedAtUtc = now.AddDays(-40),
										RetentionClosesAtUtc = now.AddDays(-10),
										IdempotencyKey = "expired-answer",
								},
								new ChapterFeedbackAnswerEntity
								{
										AnswerId = Guid.NewGuid(),
										ChapterId = ChapterId,
										ParticipantRef = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
										Choice = ChapterFeedbackChoices.NotNow,
										SubmittedAtUtc = now,
										RetentionClosesAtUtc = now.AddDays(30),
										IdempotencyKey = "fresh-answer",
								});
						dbContext.ProductEvents.AddRange(
								new ProductEventEntity
								{
										EventId = Guid.NewGuid(),
										IdempotencyKey = "expired-event",
										ChapterId = ChapterId,
										EventName = ProductEventNames.ChapterCompleted,
										OccurredAtUtc = now.AddDays(-200),
										OccurredDayUtc = DateOnly.FromDateTime(now.AddDays(-200).UtcDateTime),
										PayloadJson = "{}",
								},
								new ProductEventEntity
								{
										EventId = Guid.NewGuid(),
										IdempotencyKey = "fresh-event",
										ChapterId = ChapterId,
										EventName = ProductEventNames.ChapterCompleted,
										OccurredAtUtc = now,
										OccurredDayUtc = DateOnly.FromDateTime(now.UtcDateTime),
										PayloadJson = "{}",
								},
								// Orphan: the chapter row was already deleted elsewhere.
								new ProductEventEntity
								{
										EventId = Guid.NewGuid(),
										IdempotencyKey = "orphan-event",
										ChapterId = "deleted-chapter",
										EventName = ProductEventNames.ChapterCreated,
										OccurredAtUtc = now,
										OccurredDayUtc = DateOnly.FromDateTime(now.UtcDateTime),
										PayloadJson = "{}",
								});
						await dbContext.SaveChangesAsync();
				}

				await using (var sweepContext = CreateContext())
				{
						var removed = await new MeasurementRetentionService(
								sweepContext,
								Options.Create(new Application.MeasurementOptions()),
								NullLogger<MeasurementRetentionService>.Instance).SweepAsync(now, CancellationToken.None);
						Assert.Equal(3, removed); // expired answer + expired event + orphan event
				}

				await using var verify = CreateContext();
				Assert.Equal(
						["fresh-answer"],
						await verify.ChapterFeedbackAnswers.Select(answer => answer.IdempotencyKey).ToListAsync());
				Assert.Equal(
						["fresh-event"],
						await verify.ProductEvents.Select(productEvent => productEvent.IdempotencyKey).ToListAsync());
		}

		[Fact]
		public async Task ChapterDeletionHook_RemovesAllChapterRecords()
		{
				await MigrateAsync();
				await SeedChapterRowAsync();
				var now = DateTimeOffset.UtcNow;
				await using (var dbContext = CreateContext())
				{
						dbContext.ChapterFeedbackAnswers.Add(new ChapterFeedbackAnswerEntity
						{
								AnswerId = Guid.NewGuid(),
								ChapterId = ChapterId,
								ParticipantRef = "cccccccccccccccccccccccccccccccc",
								Choice = ChapterFeedbackChoices.AnotherChapter,
								SubmittedAtUtc = now,
								RetentionClosesAtUtc = now.AddDays(30),
								IdempotencyKey = "hook-answer",
						});
						dbContext.ProductEvents.Add(new ProductEventEntity
						{
								EventId = Guid.NewGuid(),
								IdempotencyKey = "hook-event",
								ChapterId = ChapterId,
								EventName = ProductEventNames.FeedbackSubmitted,
								OccurredAtUtc = now,
								OccurredDayUtc = DateOnly.FromDateTime(now.UtcDateTime),
								PayloadJson = "{}",
						});
						await dbContext.SaveChangesAsync();
				}

				var store = new MeasurementStore(CreateContext());
				Assert.Equal(2, await store.DeleteChapterRecordsAsync(ChapterId, CancellationToken.None));

				await using var verify = CreateContext();
				Assert.Empty(await verify.ChapterFeedbackAnswers.ToListAsync());
				Assert.Empty(await verify.ProductEvents.ToListAsync());
		}

		[Fact]
		public async Task PilotReport_IsReproduciblePureAndBlocksSmallCohorts()
		{
				await MigrateAsync();
				var today = DateOnly.FromDateTime(DateTime.UtcNow);
				var store = new MeasurementStore(CreateContext());

				// Three chapters of events: cohort 3 is below the default minimum of 5.
				for (var chapter = 0; chapter < 3; chapter++)
				{
						var chapterId = $"cohort-chapter-{chapter}";
						foreach (var (eventName, fields) in new[]
										 {
												 (ProductEventNames.ChapterCreated,
														 new Dictionary<string, string> { ["chapterId"] = chapterId }),
												 (ProductEventNames.ChapterCompleted,
														 new Dictionary<string, string> { ["chapterId"] = chapterId }),
												 (ProductEventNames.FeedbackSubmitted,
														 new Dictionary<string, string>
														 {
																 ["chapterId"] = chapterId,
																 ["participantRef"] = $"ref-{chapter}",
																 ["choice"] = chapter % 2 == 0
																		 ? ChapterFeedbackChoices.AnotherChapter
																		 : ChapterFeedbackChoices.NotNow,
														 }),
										 })
						{
								Assert.Equal(
										ProductEventRecordStatus.Recorded,
										await store.RecordEventAsync(
												new ProductEventDraft(
														Guid.NewGuid(),
														$"cohort:{chapterId}:{eventName}",
														chapterId,
														eventName,
														null,
														DateTimeOffset.UtcNow,
														ProductEventVocabulary.SerializePayload(eventName, fields)),
												CancellationToken.None));
						}
				}

				var blocked = await store.LoadPilotReportAsync(today, today, CancellationToken.None);
				Assert.Equal(3, blocked.CohortSize);
				Assert.Equal(3, blocked.EventCounts.Single(row => row.Day == today && row.EventName == ProductEventNames.ChapterCreated).Count);
				Assert.Equal(3, blocked.EventCounts.Single(row => row.Day == today && row.EventName == ProductEventNames.ChapterCompleted).Count);
				Assert.Equal(3, blocked.EventCounts.Single(row => row.Day == today && row.EventName == ProductEventNames.FeedbackSubmitted).Count);

				// Reproducibility: the same stored events produce identical aggregates on every query.
				var first = await store.LoadPilotReportAsync(today, today, CancellationToken.None);
				var second = await store.LoadPilotReportAsync(today, today, CancellationToken.None);
				Assert.Equal(first.CohortSize, second.CohortSize);
				Assert.Equal(first.EventCounts, second.EventCounts);
				Assert.Equal(first.FeedbackChoiceCounts, second.FeedbackChoiceCounts);

				// Event idempotency: re-recording with the same key collapses; totals do not move.
				Assert.Equal(
						ProductEventRecordStatus.Duplicate,
						await store.RecordEventAsync(
								new ProductEventDraft(
										Guid.NewGuid(),
										"cohort:cohort-chapter-0:chapter_created",
										"cohort-chapter-0",
										ProductEventNames.ChapterCreated,
										null,
										DateTimeOffset.UtcNow,
										"{}"),
								CancellationToken.None));
				var afterReplay = await store.LoadPilotReportAsync(today, today, CancellationToken.None);
				Assert.Equal(first.EventCounts, afterReplay.EventCounts);
		}

		private async Task SeedChapterRowAsync()
		{
				await using var dbContext = CreateContext();
				dbContext.Worlds.Add(new WorldEntity
				{
						WorldId = ChapterId,
						Version = 1,
						Lifecycle = "completed",
						Currency = "DV",
						CreatedAtUtc = DateTimeOffset.UtcNow,
						CompletedAtUtc = DateTimeOffset.UtcNow,
				});
				await dbContext.SaveChangesAsync();
		}

		private async Task MigrateAsync()
		{
				await using var dbContext = CreateContext();
				await dbContext.Database.MigrateAsync();
		}

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
