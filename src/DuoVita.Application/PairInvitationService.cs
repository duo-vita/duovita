using System.Security.Cryptography;
using System.Text;
using DuoVita.Domain;
using Microsoft.Extensions.Options;

namespace DuoVita.Application;

/// <summary>Server-side policy for the internal synthetic invitation slice.</summary>
public sealed class PairInvitationOptions
{
		public const string SectionName = "PairInvitation";

		public TimeSpan TimeToLive { get; set; } = TimeSpan.FromMinutes(15);
}

public sealed record CreatePairInvitationRequest(
		string InviteeUserName,
		bool AdultConfirmed,
		bool PrivacyAcknowledged,
		string PrivacyVersion,
		string Locale);

public sealed record PairInvitationCreated(
		Guid InvitationId,
		string Token,
		string InviteeUserName,
		string InviteeDisplayNameRu,
		string InviteeDisplayNameEn,
		DateTimeOffset ExpiresAtUtc,
		string Status);

public sealed record AcceptPairInvitationRequest(
		string Token,
		bool AdultConfirmed,
		bool PrivacyAcknowledged,
		string PrivacyVersion,
		string Locale);

public sealed record PairInvitationAccepted(
		Guid InvitationId,
		string ChapterId,
		string Status,
		DateTimeOffset AcceptedAtUtc);

/// <summary>
/// Creates and resolves invitations between the existing synthetic participants. Raw tokens exist only
/// in this application service and in the one-time creation response; persistence receives only SHA-256.
/// </summary>
public sealed class PairInvitationService(
		ISyntheticUserDirectory syntheticUsers,
		IChapterMembership invitations,
		IOptions<PairInvitationOptions> options,
		TimeProvider timeProvider)
{
		public const string ActiveConsentVersion = "consent-v1";
		public const string CurrentPrivacyVersion = "privacy-v1";

		public async Task<PairInvitationCreated> CreateAsync(
				SessionContext session,
				CreatePairInvitationRequest request,
				CancellationToken cancellationToken)
		{
				ArgumentNullException.ThrowIfNull(request);
				var now = timeProvider.GetUtcNow();
				var allUsers = await syntheticUsers.GetAllAsync(cancellationToken);
				var inviter = RequireSyntheticParticipant(session.RequireUserName(), allUsers);
				var invitee = RequireSyntheticParticipant(request.InviteeUserName, allUsers);
				ValidateConfirmations(request.AdultConfirmed, request.PrivacyAcknowledged, request.PrivacyVersion, request.Locale);

				if (string.Equals(inviter.UserName, invitee.UserName, StringComparison.Ordinal))
				{
						throw new DomainException(DomainErrorCode.Validation, "A participant cannot invite themself.");
				}

				var ttl = options.Value.TimeToLive;
				if (ttl <= TimeSpan.Zero)
				{
						throw new InvalidOperationException("Pair invitation TTL must be positive.");
				}

				var invitationId = Guid.NewGuid();
				var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
				var tokenHash = ComputeTokenHash(rawToken);
				var pairKey = BuildPairKey(inviter.UserName, invitee.UserName);

				var result = await invitations.CreatePairInvitationAsync(
						new PairInvitationCreation(
								invitationId,
								inviter.UserName,
								invitee.UserName,
								pairKey,
								tokenHash,
								FirstHomeScenario.DefinitionId,
								FirstHomeScenario.DefinitionVersion,
								ActiveConsentVersion,
								request.AdultConfirmed,
								request.PrivacyAcknowledged,
								request.PrivacyVersion,
								NormalizeLocale(request.Locale),
								now,
								now.Add(ttl)),
						cancellationToken);

				if (result.Status == PairInvitationStoreStatus.Conflict)
				{
						throw new DomainException(DomainErrorCode.Conflict, "This pair already has a pending invitation.");
				}

				if (result.Status != PairInvitationStoreStatus.Succeeded)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Invitation could not be created.");
				}

				return new PairInvitationCreated(
						invitationId,
						rawToken,
						invitee.UserName,
						invitee.DisplayNameRu,
						invitee.DisplayNameEn,
						now.Add(ttl),
						PairInvitationStatus.Pending);
		}

		public async Task<PairInvitationAccepted> AcceptAsync(
				Guid invitationId,
				SessionContext session,
				AcceptPairInvitationRequest request,
				CancellationToken cancellationToken)
		{
				ArgumentNullException.ThrowIfNull(request);
				RequireInvitationId(invitationId);
				ValidateTokenShape(request.Token);
				ValidateConfirmations(request.AdultConfirmed, request.PrivacyAcknowledged, request.PrivacyVersion, request.Locale);

				var allUsers = await syntheticUsers.GetAllAsync(cancellationToken);
				var actor = RequireSyntheticParticipant(session.RequireUserName(), allUsers);
				var now = timeProvider.GetUtcNow();
				var result = await invitations.AcceptPairInvitationAsync(
						new PairInvitationAcceptance(
								invitationId,
								ComputeTokenHash(request.Token),
								actor.UserName,
								request.AdultConfirmed,
								request.PrivacyAcknowledged,
								request.PrivacyVersion,
								NormalizeLocale(request.Locale),
								ActiveConsentVersion,
								now),
						cancellationToken);

				return result.Status switch
				{
						PairInvitationStoreStatus.Succeeded => new PairInvitationAccepted(
								invitationId,
								RequireCreatedChapter(result),
								PairInvitationStatus.Accepted,
								RequireResolutionTime(result)),
						PairInvitationStoreStatus.NotFound => throw UnknownInvitation(),
						PairInvitationStoreStatus.Forbidden => throw new DomainException(
								DomainErrorCode.Forbidden,
								"Only the invited synthetic participant may accept this invitation."),
						PairInvitationStoreStatus.Conflict => throw new DomainException(
								DomainErrorCode.Conflict,
								"The acceptance request conflicts with the already resolved invitation."),
						_ => throw new DomainException(DomainErrorCode.Conflict, "Invitation acceptance failed."),
				};
		}

		public Task DeclineAsync(Guid invitationId, SessionContext session, CancellationToken cancellationToken) =>
				ResolveAsync(invitationId, session, PairInvitationResolution.Declined, cancellationToken);

		public Task RevokeAsync(Guid invitationId, SessionContext session, CancellationToken cancellationToken) =>
				ResolveAsync(invitationId, session, PairInvitationResolution.Revoked, cancellationToken);

		private async Task ResolveAsync(
				Guid invitationId,
				SessionContext session,
				PairInvitationResolution resolution,
				CancellationToken cancellationToken)
		{
				RequireInvitationId(invitationId);
				var allUsers = await syntheticUsers.GetAllAsync(cancellationToken);
				var actor = RequireSyntheticParticipant(session.RequireUserName(), allUsers);
				var result = await invitations.ResolvePairInvitationAsync(
						new PairInvitationResolutionCommand(invitationId, actor.UserName, resolution, timeProvider.GetUtcNow()),
						cancellationToken);

				switch (result.Status)
				{
						case PairInvitationStoreStatus.Succeeded:
								return;
						case PairInvitationStoreStatus.NotFound:
								throw UnknownInvitation();
						case PairInvitationStoreStatus.Forbidden:
								throw new DomainException(DomainErrorCode.Forbidden, "This actor cannot resolve the invitation.");
						case PairInvitationStoreStatus.Conflict:
								throw new DomainException(DomainErrorCode.Conflict, "The invitation is already resolved.");
						default:
								throw new DomainException(DomainErrorCode.Conflict, "Invitation could not be resolved.");
				}
		}

		private static SyntheticUser RequireSyntheticParticipant(
				string? userName,
				IReadOnlyList<SyntheticUser> users)
		{
				var normalized = NormalizeIdentity(userName);
				var user = users.FirstOrDefault(candidate =>
						string.Equals(candidate.UserName, normalized, StringComparison.OrdinalIgnoreCase));
				if (user is null || user.IsAdmin || !user.HasRole(SyntheticRoles.Participant))
				{
						throw new DomainException(DomainErrorCode.Forbidden, "Only an existing synthetic participant may use invitations.");
				}

				return user with { UserName = NormalizeIdentity(user.UserName) };
		}

		private static void ValidateConfirmations(
				bool adultConfirmed,
				bool privacyAcknowledged,
				string privacyVersion,
				string locale)
		{
				if (!adultConfirmed || !privacyAcknowledged)
				{
						throw new DomainException(DomainErrorCode.Validation, "Adult and privacy confirmations are required.");
				}

				if (!string.Equals(privacyVersion, CurrentPrivacyVersion, StringComparison.Ordinal))
				{
						throw new DomainException(DomainErrorCode.Validation, "The privacy acknowledgement version is not current.");
				}

				if (NormalizeLocale(locale) is not ("ru" or "en"))
				{
						throw new DomainException(DomainErrorCode.Validation, "Locale must be 'ru' or 'en'.");
				}
		}

		private static void ValidateTokenShape(string token)
		{
				if (string.IsNullOrEmpty(token) || token.Length != 64 || !token.All(Uri.IsHexDigit))
				{
						throw new DomainException(DomainErrorCode.Validation, "The invitation token is invalid.");
				}
		}

		private static string ComputeTokenHash(string token) =>
				Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

		private static string BuildPairKey(string first, string second)
		{
				var normalized = new[] { NormalizeIdentity(first), NormalizeIdentity(second) };
				Array.Sort(normalized, StringComparer.Ordinal);
				return string.Join('|', normalized);
		}

		private static string NormalizeIdentity(string? value)
		{
				var normalized = value?.Trim().ToLowerInvariant();
				if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 32)
				{
						throw new DomainException(DomainErrorCode.Validation, "Synthetic user name is required.");
				}

				return normalized;
		}

		private static string NormalizeLocale(string locale) => locale?.Trim().ToLowerInvariant() ?? string.Empty;

		private static void RequireInvitationId(Guid invitationId)
		{
				if (invitationId == Guid.Empty)
				{
						throw new DomainException(DomainErrorCode.Validation, "Invitation identifier is required.");
				}
		}

		private static string RequireCreatedChapter(PairInvitationOperationResult result) =>
				result.CreatedChapterId ?? throw new DomainException(DomainErrorCode.Conflict, "Acceptance did not create a chapter.");

		private static DateTimeOffset RequireResolutionTime(PairInvitationOperationResult result) =>
				result.ResolvedAtUtc ?? throw new DomainException(DomainErrorCode.Conflict, "Acceptance did not record a resolution time.");

		private static DomainException UnknownInvitation() => new(
				DomainErrorCode.NotFound,
				"Invitation not found.");
}

public static class PairInvitationStatus
{
		public const string Pending = "pending";
		public const string Accepted = "accepted";
		public const string Declined = "declined";
		public const string Revoked = "revoked";
		public const string Expired = "expired";
}
