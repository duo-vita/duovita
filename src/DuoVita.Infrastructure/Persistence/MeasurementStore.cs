using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// #54 durable measurement storage (FR-301/305/306/307). Every write runs in one transaction;
/// event inserts collapse on the unique idempotency key; feedback answers supersede atomically
/// under the unique active-answer index. Nothing here ever stores message text, wish content or
/// direct identities.
/// </summary>
public sealed class MeasurementStore(DuoVitaDbContext dbContext) : IMeasurementStore
{
		public async Task<FeedbackCommitResult> SubmitFeedbackAsync(
				FeedbackSubmission submission,
				CancellationToken cancellationToken)
		{
				for (var attempt = 0; attempt < 3; attempt++)
				{
						try
						{
								return await SubmitFeedbackOnceAsync(submission, cancellationToken);
						}
						catch (DbUpdateException exception) when (
								exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } &&
								attempt < 2)
						{
								// A concurrent resubmission from the same participant won the active-answer slot:
								// retry against the committed state (SC-302 keeps exactly one active answer).
								dbContext.ChangeTracker.Clear();
						}
				}

				throw new InvalidOperationException("Feedback submission could not be committed after retries.");
		}

		public async Task<ProductEventRecordStatus> RecordEventAsync(
				ProductEventDraft draft,
				CancellationToken cancellationToken)
		{
				// The vocabulary is enforced at the boundary: an unknown name or field never reaches
				// storage (FR-303). The check repeats here so every write path is covered.
				ProductEventVocabulary.Validate(draft.EventName, PayloadFieldNames(draft.PayloadJson));

				var existing = await dbContext.ProductEvents
						.AnyAsync(productEvent => productEvent.IdempotencyKey == draft.IdempotencyKey, cancellationToken);
				if (existing)
				{
						return ProductEventRecordStatus.Duplicate;
				}

				dbContext.ProductEvents.Add(new ProductEventEntity
				{
						EventId = draft.EventId,
						IdempotencyKey = draft.IdempotencyKey,
						ChapterId = draft.ChapterId,
						EventName = draft.EventName,
						ParticipantRef = draft.ParticipantRef,
						OccurredAtUtc = draft.OccurredAtUtc,
						OccurredDayUtc = DateOnly.FromDateTime(draft.OccurredAtUtc.UtcDateTime),
						PayloadJson = draft.PayloadJson,
				});
				try
				{
						await dbContext.SaveChangesAsync(cancellationToken);
						return ProductEventRecordStatus.Recorded;
				}
				catch (DbUpdateException exception)
						when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
				{
						// A concurrent writer inserted the same idempotency key: the replay collapsed (FR-305).
						dbContext.ChangeTracker.Clear();
						return ProductEventRecordStatus.Duplicate;
				}
		}

		public async Task<PilotReportData> LoadPilotReportAsync(
				DateOnly fromDay,
				DateOnly toDay,
				CancellationToken cancellationToken)
		{
				// Pure query over stored events: the same rows always produce the same aggregates (FR-306).
				var eventCounts = await dbContext.ProductEvents
						.Where(productEvent =>
								productEvent.OccurredDayUtc >= fromDay &&
								productEvent.OccurredDayUtc <= toDay)
						.GroupBy(productEvent => new { productEvent.EventName, productEvent.OccurredDayUtc })
						.Select(group => new { group.Key.EventName, group.Key.OccurredDayUtc, Count = group.Count() })
						.ToListAsync(cancellationToken);

				var feedbackChoiceCounts = await dbContext.ProductEvents
						.Where(productEvent =>
								productEvent.EventName == ProductEventNames.FeedbackSubmitted &&
								productEvent.OccurredDayUtc >= fromDay &&
								productEvent.OccurredDayUtc <= toDay)
						.GroupBy(productEvent => productEvent.PayloadJson)
						.Select(group => new { PayloadJson = group.Key, Count = group.Count() })
						.ToListAsync(cancellationToken);

				var cohortSize = await dbContext.ProductEvents
						.Where(productEvent =>
								productEvent.OccurredDayUtc >= fromDay &&
								productEvent.OccurredDayUtc <= toDay &&
								productEvent.ChapterId != null)
						.Select(productEvent => productEvent.ChapterId!)
						.Distinct()
						.CountAsync(cancellationToken);

				var choiceCounts = feedbackChoiceCounts
						.Select(row => (Choice: ExtractChoice(row.PayloadJson), row.Count))
						.Where(row => row.Choice is not null)
						.GroupBy(row => row.Choice!)
						.Select(group => (Choice: group.Key, Count: group.Sum(row => row.Count)))
						.OrderBy(row => row.Choice, StringComparer.Ordinal)
						.ToList();

				return new PilotReportData(
						cohortSize,
						eventCounts
								.OrderBy(row => row.OccurredDayUtc)
								.ThenBy(row => row.EventName, StringComparer.Ordinal)
								.Select(row => (row.EventName, row.OccurredDayUtc, row.Count))
								.ToList(),
						choiceCounts);
		}

		public async Task<int> DeleteChapterRecordsAsync(string chapterId, CancellationToken cancellationToken)
		{
				var removedAnswers = await dbContext.ChapterFeedbackAnswers
						.Where(answer => answer.ChapterId == chapterId)
						.ExecuteDeleteAsync(cancellationToken);
				var removedEvents = await dbContext.ProductEvents
						.Where(productEvent => productEvent.ChapterId == chapterId)
						.ExecuteDeleteAsync(cancellationToken);
				return removedAnswers + removedEvents;
		}

		private async Task<FeedbackCommitResult> SubmitFeedbackOnceAsync(
				FeedbackSubmission submission,
				CancellationToken cancellationToken)
		{
				dbContext.ChangeTracker.Clear();
				await using var transaction = await dbContext.Database.BeginTransactionAsync(
						System.Data.IsolationLevel.ReadCommitted,
						cancellationToken);

				// A retried request with the same key replays the stored answer (no new row, no new event).
				var replayed = await dbContext.ChapterFeedbackAnswers
						.Where(answer =>
								answer.ChapterId == submission.ChapterId &&
								answer.ParticipantRef == submission.ParticipantRef &&
								answer.IdempotencyKey == submission.IdempotencyKey)
						.SingleOrDefaultAsync(cancellationToken);
				if (replayed is not null)
				{
						await transaction.CommitAsync(cancellationToken);
						dbContext.ChangeTracker.Clear();
						return new FeedbackCommitResult(
								FeedbackCommitStatus.Replayed,
								replayed.SubmittedAtUtc,
								replayed.SupersededPrevious);
				}

				var priorActive = await dbContext.ChapterFeedbackAnswers
						.Where(answer =>
								answer.ChapterId == submission.ChapterId &&
								answer.ParticipantRef == submission.ParticipantRef &&
								answer.SupersededAtUtc == null)
						.SingleOrDefaultAsync(cancellationToken);
				var supersededPrevious = priorActive is not null;
				if (priorActive is not null)
				{
						priorActive.SupersededAtUtc = submission.SubmittedAtUtc;
				}

				dbContext.ChapterFeedbackAnswers.Add(new ChapterFeedbackAnswerEntity
				{
						AnswerId = submission.AnswerId,
						ChapterId = submission.ChapterId,
						ParticipantRef = submission.ParticipantRef,
						Choice = submission.Choice,
						SubmittedAtUtc = submission.SubmittedAtUtc,
						RetentionClosesAtUtc = submission.RetentionClosesAtUtc,
						SupersededPrevious = supersededPrevious,
						IdempotencyKey = submission.IdempotencyKey,
				});

				// The answer and its feedback_submitted event commit together: answer state and the
				// measurement stream can never disagree (FR-305).
				dbContext.ProductEvents.Add(new ProductEventEntity
				{
						EventId = Guid.NewGuid(),
						IdempotencyKey = $"feedback:{submission.ChapterId}:{submission.IdempotencyKey}",
						ChapterId = submission.ChapterId,
						EventName = ProductEventNames.FeedbackSubmitted,
						ParticipantRef = submission.ParticipantRef,
						OccurredAtUtc = submission.SubmittedAtUtc,
						OccurredDayUtc = DateOnly.FromDateTime(submission.SubmittedAtUtc.UtcDateTime),
						PayloadJson = ProductEventVocabulary.SerializePayload(
								ProductEventNames.FeedbackSubmitted,
								new Dictionary<string, string>(StringComparer.Ordinal)
								{
										["chapterId"] = submission.ChapterId,
										["participantRef"] = submission.ParticipantRef,
										["choice"] = submission.Choice,
								}),
				});

				await dbContext.SaveChangesAsync(cancellationToken);
				await transaction.CommitAsync(cancellationToken);
				dbContext.ChangeTracker.Clear();
				return new FeedbackCommitResult(
						FeedbackCommitStatus.Recorded,
						submission.SubmittedAtUtc,
						supersededPrevious);
		}

		private static List<string> PayloadFieldNames(string payloadJson)
		{
				using var document = System.Text.Json.JsonDocument.Parse(payloadJson);
				return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
						? document.RootElement.EnumerateObject().Select(property => property.Name).ToList()
						: [];
		}

		private static string? ExtractChoice(string payloadJson)
		{
				try
				{
						using var document = System.Text.Json.JsonDocument.Parse(payloadJson);
						return document.RootElement.TryGetProperty("choice", out var choice) &&
								choice.ValueKind == System.Text.Json.JsonValueKind.String
								? choice.GetString()
								: null;
				}
				catch (System.Text.Json.JsonException)
				{
						return null;
				}
		}
}
