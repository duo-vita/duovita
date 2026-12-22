using DuoVita.Domain;

namespace DuoVita.Application;

/// <summary>
/// Actor authorization snapshot for one chapter. Membership is authoritative application data and
/// must not be inferred from a public world view or from an admin role.
/// </summary>
public sealed record ChapterMembershipSnapshot(
		string ChapterId,
		string UserName,
		string ParticipantId,
		int Order,
		MembershipStatus Status,
		string? ActiveConsentVersion,
		bool ConsentIsCurrent,
		bool AdultConfirmed,
		bool PrivacyAcknowledged,
		DateTimeOffset? JoinedAtUtc,
		DateTimeOffset? ExitedAtUtc)
{
		public bool IsActive =>
				Status == MembershipStatus.Active &&
				ConsentIsCurrent &&
				AdultConfirmed &&
				PrivacyAcknowledged &&
				!string.IsNullOrWhiteSpace(ActiveConsentVersion) &&
				JoinedAtUtc is not null &&
				ExitedAtUtc is null;
}

/// <summary>
/// Port for the authoritative membership snapshot checked before every chapter read, command and
/// live-subscription authorization decision. Infrastructure owns the current-consent policy.
/// </summary>
public interface IChapterMembership
{
		Task<ChapterMembershipSnapshot?> GetChapterMembershipAsync(
				string chapterId,
				string actorUserName,
				CancellationToken cancellationToken)
		{
				return Task.FromException<ChapterMembershipSnapshot?>(new NotSupportedException(
						"Chapter membership lookup is not implemented by this gateway yet."));
		}

		Task<PairInvitationOperationResult> CreatePairInvitationAsync(
				PairInvitationCreation creation,
				CancellationToken cancellationToken) =>
				Task.FromException<PairInvitationOperationResult>(new NotSupportedException(
						"Pair invitation creation is not implemented by this gateway."));

		Task<PairInvitationOperationResult> AcceptPairInvitationAsync(
				PairInvitationAcceptance acceptance,
				CancellationToken cancellationToken) =>
				Task.FromException<PairInvitationOperationResult>(new NotSupportedException(
						"Pair invitation acceptance is not implemented by this gateway."));

		Task<PairInvitationOperationResult> ResolvePairInvitationAsync(
				PairInvitationResolutionCommand resolution,
				CancellationToken cancellationToken) =>
				Task.FromException<PairInvitationOperationResult>(new NotSupportedException(
						"Pair invitation resolution is not implemented by this gateway."));
}

public enum PairInvitationStoreStatus
{
		Succeeded = 1,
		NotFound = 2,
		Forbidden = 3,
		Conflict = 4,
}

public enum PairInvitationResolution
{
		Declined = 1,
		Revoked = 2,
}

public sealed record PairInvitationCreation(
		Guid InvitationId,
		string InviterUserName,
		string InviteeUserName,
		string PairKey,
		string TokenHash,
		string ScenarioDefinitionId,
		int ScenarioDefinitionVersion,
		string ActiveConsentVersion,
		bool InviterAdultConfirmed,
		bool InviterPrivacyAcknowledged,
		string InviterPrivacyVersion,
		string InviterLocale,
		DateTimeOffset CreatedAtUtc,
		DateTimeOffset ExpiresAtUtc);

public sealed record PairInvitationAcceptance(
		Guid InvitationId,
		string TokenHash,
		string ActorUserName,
		bool AdultConfirmed,
		bool PrivacyAcknowledged,
		string PrivacyVersion,
		string Locale,
		string ActiveConsentVersion,
		DateTimeOffset AcceptedAtUtc);

public sealed record PairInvitationResolutionCommand(
		Guid InvitationId,
		string ActorUserName,
		PairInvitationResolution Resolution,
		DateTimeOffset ResolvedAtUtc);

public sealed record PairInvitationOperationResult(
		PairInvitationStoreStatus Status,
		string? CreatedChapterId = null,
		DateTimeOffset? ResolvedAtUtc = null);

/// <summary>Enforces the membership boundary without granting an admin gameplay bypass.</summary>
public static class ChapterMembershipAuthorization
{
		public static ChapterMembershipSnapshot RequireActive(
				string chapterId,
				string actorUserName,
				ChapterMembershipSnapshot? membership)
		{
				if (membership is null ||
						!string.Equals(membership.ChapterId, chapterId, StringComparison.Ordinal) ||
						!string.Equals(membership.UserName, actorUserName, StringComparison.Ordinal) ||
						!membership.IsActive)
				{
						throw new DomainException(
								DomainErrorCode.Forbidden,
								"Only an active, consenting chapter member may access this chapter.");
				}

				return membership;
		}
}
