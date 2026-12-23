using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.Extensions.Logging;

namespace DuoVita.Infrastructure.Outbox;

/// <summary>
/// Maps the EXISTING outbox stream onto the approved product event vocabulary (FR-303): no parallel
/// emission, no double counting — the outbox row is the only source. Outbox types with no
/// vocabulary entry (invalidations, message notifications, progression signals) are deliberately
/// skipped: an unknown or unmapped name is never emitted. Payloads are reduced to the approved
/// fields; message and wish content have no path into storage (FR-304).
/// </summary>
public sealed class OutboxProductEventIngest(
		IMeasurementStore measurementStore,
		ILogger<OutboxProductEventIngest> logger) : IProductEventIngest
{
		private static readonly Dictionary<string, string> VocabularyMap =
				new(StringComparer.Ordinal)
				{
						[ChapterEventTypes.ChapterCreated] = ProductEventNames.ChapterCreated,
						[ChapterEventTypes.WishesSubmitted] = ProductEventNames.WishSubmitted,
						[ChapterEventTypes.WishesRevealed] = ProductEventNames.WishesRevealed,
						[ChapterEventTypes.ProposalCreated] = ProductEventNames.PurchaseProposed,
						[ChapterEventTypes.ProposalConfirmed] = ProductEventNames.PurchaseConfirmed,
						[WorldEventTypes.PurchaseProposed] = ProductEventNames.PurchaseProposed,
						[WorldEventTypes.PurchaseConfirmed] = ProductEventNames.PurchaseConfirmed,
						[ChapterEventTypes.FinishRequested] = ProductEventNames.CompletionRequested,
						[ChapterEventTypes.ChapterCompleted] = ProductEventNames.ChapterCompleted,
				};

		public async Task<bool> IngestAsync(OutboxEventRecord record, CancellationToken cancellationToken)
		{
				if (!VocabularyMap.TryGetValue(record.Type, out var eventName))
				{
						// Not part of the vocabulary: skip silently (invalidations and transport-only events).
						return false;
				}

				// Pseudonymous participant reference where the outbox payload carries the acting
				// participant: chapter commands carry a salted actorRef, legacy purchase rows carry the
				// user name which is hashed here. Only the pseudonymous value is stored (FR-304) and only
				// when the event's approved allow-list contains participantRef (FR-303).
				var participantRef = ExtractParticipantRef(record.Type, eventName, record.PayloadJson);

				// Idempotency per outbox row: relay replays and restarts collapse to exactly one event (FR-305).
				var status = await measurementStore.RecordEventAsync(
						new ProductEventDraft(
								Guid.NewGuid(),
								$"outbox:{record.EventId}",
								record.WorldId,
								eventName,
								participantRef,
								record.OccurredAtUtc,
								ProductEventVocabulary.SerializePayload(
										eventName,
										BuildFields(eventName, record.WorldId, participantRef))),
						cancellationToken);

				if (status == ProductEventRecordStatus.Recorded)
				{
						logger.LogDebug("Recorded product event {EventName} for chapter {ChapterId}", eventName, record.WorldId);
				}

				return true;
		}

		private static Dictionary<string, string> BuildFields(
				string eventName,
				string worldId,
				string? participantRef)
		{
				var fields = new Dictionary<string, string>(StringComparer.Ordinal)
				{
						["chapterId"] = worldId,
				};
				if (participantRef is not null && ProductEventVocabulary.FieldIsApproved(eventName, "participantRef"))
				{
						fields["participantRef"] = participantRef;
				}

				return fields;
		}

		/// <summary>
		/// Resolves the acting participant's pseudonymous reference for one outbox row: chapter-command
		/// payloads already carry the salted actorRef; legacy purchase payloads carry the user name,
		/// which is hashed here. Never returns an identity; never returns anything the vocabulary does
		/// not approve for the event.
		/// </summary>
		private static string? ExtractParticipantRef(string outboxType, string eventName, string payloadJson)
		{
				try
				{
						using var document = JsonDocument.Parse(payloadJson);
						var root = document.RootElement;
						if (root.ValueKind != JsonValueKind.Object)
						{
								return null;
						}

						// Chapter-command payloads: already pseudonymous (grain-side salted hash).
						if (root.TryGetProperty("actorRef", out var actorRefElement) &&
								actorRefElement.ValueKind == JsonValueKind.String &&
								IsPseudonymousRef(actorRefElement.GetString()) &&
								ProductEventVocabulary.FieldIsApproved(eventName, "participantRef"))
						{
								return actorRefElement.GetString();
						}

						// Legacy purchase payloads carry the acting user name; hash it here, never store it.
						if (root.TryGetProperty("purchase", out var purchase) &&
								purchase.ValueKind == JsonValueKind.Object &&
								ProductEventVocabulary.FieldIsApproved(eventName, "participantRef"))
						{
								var actorName = string.Equals(outboxType, WorldEventTypes.PurchaseConfirmed, StringComparison.Ordinal)
										? purchase.TryGetProperty("confirmedBy", out var confirmedBy) &&
												confirmedBy.ValueKind == JsonValueKind.String
												? confirmedBy.GetString()
												: null
										: purchase.TryGetProperty("proposedBy", out var proposedBy) &&
												proposedBy.ValueKind == JsonValueKind.String
												? proposedBy.GetString()
												: null;
								if (!string.IsNullOrWhiteSpace(actorName))
								{
										return PseudonymousParticipantRef.For(actorName);
								}
						}

						return null;
				}
				catch (JsonException)
				{
						return null;
				}
		}

		private static bool IsPseudonymousRef(string? value) =>
				value is { Length: 32 } && value.All(char.IsAsciiHexDigit);
}
