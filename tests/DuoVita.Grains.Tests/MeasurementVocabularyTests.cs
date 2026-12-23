using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #54 vocabulary enforcement (T002/T005): the server-side registry rejects any unknown event name
/// and any payload field outside an event's approved allow-list, so an off-vocabulary event can
/// never be emitted or stored (FR-303).
/// </summary>
public sealed class MeasurementVocabularyTests
{
		[Fact]
		public void Vocabulary_ContainsExactlyTheApprovedEventNames()
		{
				Assert.Equal(
						new[]
						{
								ProductEventNames.ChapterCreated,
								ProductEventNames.WishSubmitted,
								ProductEventNames.WishesRevealed,
								ProductEventNames.PurchaseProposed,
								ProductEventNames.PurchaseConfirmed,
								ProductEventNames.CompletionRequested,
								ProductEventNames.ChapterCompleted,
								ProductEventNames.FeedbackSubmitted,
								ProductEventNames.ReminderOptInChanged,
						},
						ProductEventNames.All);
				Assert.All(ProductEventNames.All, name => Assert.True(ProductEventVocabulary.IsApproved(name)));
		}

		[Fact]
		public void UnknownEventName_IsRejected()
		{
				foreach (var name in new[] { "", "compatibility_score", "attractiveness_rating", "message_posted", "leaderboard" })
				{
						var exception = Assert.Throws<DomainException>(() =>
								ProductEventVocabulary.Validate(name, ["chapterId"]));
						Assert.Equal(DomainErrorCode.Validation, exception.Code);
						Assert.False(ProductEventVocabulary.IsApproved(name));
				}
		}

		[Fact]
		public void UnknownPayloadField_IsRejected()
		{
				foreach (var (eventName, badField) in new[]
								 {
										 (ProductEventNames.FeedbackSubmitted, "message"),
										 (ProductEventNames.FeedbackSubmitted, "userName"),
										 (ProductEventNames.FeedbackSubmitted, "score"),
										 (ProductEventNames.ChapterCompleted, "freeText"),
										 (ProductEventNames.ReminderOptInChanged, "chapterId"),
										 (ProductEventNames.ChapterCreated, "participantRef"),
								 })
				{
						var exception = Assert.Throws<DomainException>(() =>
								ProductEventVocabulary.Validate(eventName, [badField]));
						Assert.Equal(DomainErrorCode.Validation, exception.Code);
						Assert.False(ProductEventVocabulary.PayloadIsApproved(
								eventName,
								JsonSerializer.Serialize(new Dictionary<string, string> { [badField] = "x" })));
				}
		}

		[Fact]
		public void ApprovedFields_AcceptedAndSerializedDeterministically()
		{
				var payload = ProductEventVocabulary.SerializePayload(
						ProductEventNames.FeedbackSubmitted,
						new Dictionary<string, string>(StringComparer.Ordinal)
						{
								["chapterId"] = "chapter-1",
								["participantRef"] = "0123456789abcdef0123456789abcdef",
								["choice"] = ChapterFeedbackChoices.AnotherChapter,
						});
				ProductEventVocabulary.Validate(ProductEventNames.FeedbackSubmitted, ["chapterId", "participantRef", "choice"]);
				Assert.True(ProductEventVocabulary.PayloadIsApproved(ProductEventNames.FeedbackSubmitted, payload));

				// Round-trip: the payload carries no free text beyond the approved structural values.
				using var document = JsonDocument.Parse(payload);
				var fields = document.RootElement.EnumerateObject().Select(property => property.Name).Order().ToList();
				Assert.Equal(["chapterId", "choice", "participantRef"], fields);
		}

		[Fact]
		public void ParticipantRef_IsPseudonymousDeterministicAndNeverTheUserName()
		{
				var alice = PseudonymousParticipantRef.For("alice");
				var bob = PseudonymousParticipantRef.For("bob");

				Assert.Equal(32, alice.Length);
				Assert.Equal(alice, PseudonymousParticipantRef.For("alice"));
				Assert.NotEqual(alice, bob);
				Assert.DoesNotContain("alice", alice, StringComparison.Ordinal);
				Assert.DoesNotContain("bob", bob, StringComparison.Ordinal);
				Assert.Matches("^[0-9A-F]{32}$", alice);
		}
}
