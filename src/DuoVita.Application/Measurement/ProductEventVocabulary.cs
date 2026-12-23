using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DuoVita.Domain;

namespace DuoVita.Application;

/// <summary>The approved, reviewed and server-enforced product event vocabulary (FR-303).</summary>
public static class ProductEventNames
{
		public const string ChapterCreated = "chapter_created";
		public const string WishSubmitted = "wish_submitted";
		public const string WishesRevealed = "wishes_revealed";
		public const string PurchaseProposed = "purchase_proposed";
		public const string PurchaseConfirmed = "purchase_confirmed";
		public const string CompletionRequested = "completion_requested";
		public const string ChapterCompleted = "chapter_completed";
		public const string FeedbackSubmitted = "feedback_submitted";
		public const string ReminderOptInChanged = "reminder_opt_in_changed";

		public static readonly IReadOnlyList<string> All =
		[
				ChapterCreated,
				WishSubmitted,
				WishesRevealed,
				PurchaseProposed,
				PurchaseConfirmed,
				CompletionRequested,
				ChapterCompleted,
				FeedbackSubmitted,
				ReminderOptInChanged,
		];
}

/// <summary>
/// Server-enforced registry of the approved event vocabulary. Every emission MUST name an approved
/// event and carry ONLY its approved payload fields: an unknown event name or an unknown field is
/// rejected here and therefore never emitted or stored (FR-303/304).
/// </summary>
public static class ProductEventVocabulary
{
		private static readonly Dictionary<string, IReadOnlySet<string>> ApprovedFields = new(StringComparer.Ordinal)
		{
				// Pair-level lifecycle moments carry no participant reference.
				[ProductEventNames.ChapterCreated] = new HashSet<string>(StringComparer.Ordinal) { "chapterId" },
				[ProductEventNames.WishesRevealed] = new HashSet<string>(StringComparer.Ordinal) { "chapterId" },

				// Participant-level moments carry a pseudonymous participant reference only.
				[ProductEventNames.WishSubmitted] = new HashSet<string>(StringComparer.Ordinal) { "chapterId", "participantRef" },
				[ProductEventNames.PurchaseProposed] = new HashSet<string>(StringComparer.Ordinal) { "chapterId", "participantRef" },
				[ProductEventNames.PurchaseConfirmed] = new HashSet<string>(StringComparer.Ordinal) { "chapterId", "participantRef" },
				[ProductEventNames.CompletionRequested] = new HashSet<string>(StringComparer.Ordinal) { "chapterId", "participantRef" },
				[ProductEventNames.ChapterCompleted] = new HashSet<string>(StringComparer.Ordinal) { "chapterId" },
				[ProductEventNames.FeedbackSubmitted] = new HashSet<string>(StringComparer.Ordinal) { "chapterId", "participantRef", "choice" },
				[ProductEventNames.ReminderOptInChanged] = new HashSet<string>(StringComparer.Ordinal) { "participantRef", "optIn" },
		};

		/// <summary>True only for a name inside the approved vocabulary.</summary>
		public static bool IsApproved(string eventName) =>
				!string.IsNullOrWhiteSpace(eventName) && ApprovedFields.ContainsKey(eventName);

		/// <summary>True when a single field is on the event's approved allow-list.</summary>
		public static bool FieldIsApproved(string eventName, string fieldName) =>
				IsApproved(eventName) && ApprovedFields[eventName].Contains(fieldName);

		/// <summary>Rejects any event name or payload field outside the registry (FR-303).</summary>
		public static void Validate(string eventName, IEnumerable<string> fieldNames)
		{
				if (!IsApproved(eventName))
				{
						throw new DomainException(DomainErrorCode.Validation, $"Event '{eventName}' is not in the approved product event vocabulary.");
				}

				var approved = ApprovedFields[eventName];
				foreach (var field in fieldNames)
				{
						if (!approved.Contains(field))
						{
								throw new DomainException(DomainErrorCode.Validation, $"Field '{field}' is not approved for event '{eventName}'.");
						}
				}
		}

		/// <summary>
		/// Serializes a payload after vocabulary validation. Values are reduced to short structural
		/// strings; free text, message or wish content has no path into an event payload (FR-304).
		/// </summary>
		public static string SerializePayload(
				string eventName,
				IReadOnlyDictionary<string, string> fields)
		{
				Validate(eventName, fields.Keys);
				return JsonSerializer.Serialize(fields, JsonOptions);
		}

		/// <summary>True when a stored payload uses only the approved field names of its event.</summary>
		public static bool PayloadIsApproved(string eventName, string payloadJson)
		{
				if (!IsApproved(eventName))
				{
						return false;
				}

				try
				{
						using var document = JsonDocument.Parse(payloadJson);
						var approved = ApprovedFields[eventName];
						return document.RootElement.ValueKind == JsonValueKind.Object &&
								document.RootElement.EnumerateObject().All(property => approved.Contains(property.Name));
				}
				catch (JsonException)
				{
						return false;
				}
		}

		private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Deterministic pseudonymous participant reference (FR-304). The synthetic user name never enters
/// events, reports or logs; the salted hash is stable so per-participant counts stay reproducible
/// while remaining unlinkable to the identity directory.
/// </summary>
public static class PseudonymousParticipantRef
{
		private const string Salt = "duovita-product-event-ref:v1:";

		public static string For(string userName)
		{
				var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(Salt + userName));
				return Convert.ToHexString(bytes)[..32];
		}
}
