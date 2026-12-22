using System.Collections.ObjectModel;

namespace DuoVita.Domain;

public enum WishReason
{
		Comfort = 1,
		FunTogether = 2,
		Practical = 3,
		ILikeIt = 4,
		SaveForLater = 5,
}

public enum WishSubmissionStatus
{
		Draft = 1,
		Submitted = 2,
		Withdrawn = 3,
		Revealed = 4,
}

/// <summary>An author's explicit wish submission; partner privacy and reveal are enforced by the aggregate projection.</summary>
public sealed class WishSubmission
{
		private WishSubmission(
				string participantId,
				IEnumerable<string> selectionIds,
				bool reserveBudget,
				IReadOnlyDictionary<string, WishReason> reasons,
				WishSubmissionStatus status,
				long draftVersion,
				DateTimeOffset? submittedAtUtc,
				DateTimeOffset? revealedAtUtc)
		{
				ParticipantId = DomainValue.RequireText(participantId, nameof(participantId), 64);
				var selections = DomainValue.CopyAndRequire(selectionIds, nameof(selectionIds));
				SelectionIds = Array.AsReadOnly(selections.ToArray());
				Reasons = new ReadOnlyDictionary<string, WishReason>(
						new Dictionary<string, WishReason>(reasons ?? throw new DomainException(DomainErrorCode.Validation, "Wish reasons are required."), StringComparer.Ordinal));
				Status = status;
				ReserveBudget = reserveBudget;
				DraftVersion = draftVersion;
				SubmittedAtUtc = submittedAtUtc;
				RevealedAtUtc = revealedAtUtc;
				Validate();
		}

		public string ParticipantId { get; }
		public IReadOnlyList<string> SelectionIds { get; }
		public bool ReserveBudget { get; }
		public IReadOnlyDictionary<string, WishReason> Reasons { get; }
		public WishSubmissionStatus Status { get; }
		public long DraftVersion { get; }
		public DateTimeOffset? SubmittedAtUtc { get; }
		public DateTimeOffset? RevealedAtUtc { get; }

		public static WishSubmission CreateDraft(
				string participantId,
				IEnumerable<string> selectionIds,
				bool reserveBudget,
				IReadOnlyDictionary<string, WishReason> reasons,
				long draftVersion = 1) =>
				new(participantId, selectionIds, reserveBudget, reasons, WishSubmissionStatus.Draft, draftVersion, null, null);

		public WishSubmission Submit(DateTimeOffset submittedAtUtc)
		{
				if (Status != WishSubmissionStatus.Draft)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only a draft wish submission can be submitted.");
				}

				if (SelectionIds.Count == 0 && !ReserveBudget)
				{
						throw new DomainException(DomainErrorCode.Validation, "Submitting wishes requires one or more choices or reserve.");
				}

				return new WishSubmission(
						ParticipantId,
						SelectionIds,
						ReserveBudget,
						Reasons,
						WishSubmissionStatus.Submitted,
						checked(DraftVersion + 1),
						submittedAtUtc,
						null);
		}

		public WishSubmission Withdraw()
		{
				if (Status != WishSubmissionStatus.Submitted)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only submitted wishes can be withdrawn before reveal.");
				}

				return new WishSubmission(
						ParticipantId,
						SelectionIds,
						ReserveBudget,
						Reasons,
						WishSubmissionStatus.Withdrawn,
						checked(DraftVersion + 1),
						SubmittedAtUtc,
						null);
		}

		public WishSubmission Reveal(DateTimeOffset revealedAtUtc)
		{
				if (Status != WishSubmissionStatus.Submitted)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only currently submitted wishes can be revealed.");
				}

				return new WishSubmission(
						ParticipantId,
						SelectionIds,
						ReserveBudget,
						Reasons,
						WishSubmissionStatus.Revealed,
						DraftVersion,
						SubmittedAtUtc,
						revealedAtUtc);
		}

		public static WishSubmission Restore(
				string participantId,
				IEnumerable<string> selectionIds,
				bool reserveBudget,
				IReadOnlyDictionary<string, WishReason> reasons,
				WishSubmissionStatus status,
				long draftVersion,
				DateTimeOffset? submittedAtUtc,
				DateTimeOffset? revealedAtUtc) =>
				new(participantId, selectionIds, reserveBudget, reasons, status, draftVersion, submittedAtUtc, revealedAtUtc);

		private void Validate()
		{
				if (DraftVersion < 1)
				{
						throw new DomainException(DomainErrorCode.Validation, "Wish draft version must be positive.");
				}

				if (!Enum.IsDefined(Status))
				{
						throw new DomainException(DomainErrorCode.Validation, "Unknown wish submission status.");
				}

				if (SelectionIds.Count > 2)
				{
						throw new DomainException(DomainErrorCode.Validation, "A wish submission cannot contain more than two selections.");
				}

				if (SelectionIds.Any(string.IsNullOrWhiteSpace))
				{
						throw new DomainException(DomainErrorCode.Validation, "Wish item identifiers are required.");
				}

				if (SelectionIds.Distinct(StringComparer.Ordinal).Count() != SelectionIds.Count)
				{
						throw new DomainException(DomainErrorCode.Validation, "Wish selections must be distinct.");
				}

				if (ReserveBudget && SelectionIds.Count != 0)
				{
						throw new DomainException(DomainErrorCode.Validation, "Reserve is mutually exclusive with item wishes.");
				}

				if (ReserveBudget && SelectionIds.Any(id => string.Equals(id, FirstHomeScenario.ReserveItemId, StringComparison.Ordinal)))
				{
						throw new DomainException(DomainErrorCode.Validation, "Reserve is represented by ReserveBudget, not an item selection.");
				}

				if (SelectionIds.Any(id => string.Equals(id, FirstHomeScenario.ReserveItemId, StringComparison.Ordinal)))
				{
						throw new DomainException(DomainErrorCode.Validation, "Reserve cannot be a regular wish item.");
				}

				if (Reasons.Keys.Any(itemId => !SelectionIds.Contains(itemId, StringComparer.Ordinal)))
				{
						throw new DomainException(DomainErrorCode.Validation, "A wish reason must refer to a selected item.");
				}

				if (Reasons.Values.Any(reason => !Enum.IsDefined(reason)))
				{
						throw new DomainException(DomainErrorCode.Validation, "Unknown wish reason.");
				}

				if (Status == WishSubmissionStatus.Draft)
				{
						if (SubmittedAtUtc is not null || RevealedAtUtc is not null)
						{
								throw new DomainException(DomainErrorCode.Validation, "A draft cannot have submission or reveal timestamps.");
						}

						return;
				}

				if (SubmittedAtUtc is null)
				{
						throw new DomainException(DomainErrorCode.Validation, "A submitted wish requires a submission timestamp.");
				}

				if (Status == WishSubmissionStatus.Revealed)
				{
						if (RevealedAtUtc is null)
						{
								throw new DomainException(DomainErrorCode.Validation, "A revealed wish requires a reveal timestamp.");
						}
				}
				else if (RevealedAtUtc is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "Only revealed wishes can have a reveal timestamp.");
				}
		}
}
