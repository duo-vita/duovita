namespace DuoVita.Domain;

public enum MembershipStatus
{
		Invited = 1,
		Active = 2,
		Exited = 3,
}

/// <summary>Authorization and consent snapshot for one of exactly two chapter members.</summary>
public sealed class WorldMembership
{
		public const int MaxUserNameLength = 32;
		public const int MaxParticipantIdLength = 64;

		private WorldMembership(
				string userName,
				string participantId,
				string displayNameRu,
				string displayNameEn,
				int order,
				MembershipStatus status,
				string? activeConsentVersion,
				bool adultConfirmed,
				bool privacyAcknowledged,
				string? privacyVersion,
				string locale,
				DateTimeOffset? joinedAtUtc,
				DateTimeOffset? exitedAtUtc)
		{
				UserName = DomainValue.RequireText(userName, nameof(userName), MaxUserNameLength);
				ParticipantId = DomainValue.RequireText(participantId, nameof(participantId), MaxParticipantIdLength);
				DisplayNameRu = DomainValue.RequireText(displayNameRu, nameof(displayNameRu), 100);
				DisplayNameEn = DomainValue.RequireText(displayNameEn, nameof(displayNameEn), 100);
				if (order is not (0 or 1))
				{
						throw new DomainException(DomainErrorCode.Validation, "Membership order must be zero or one.");
				}

				if (locale is not ("ru" or "en"))
				{
						throw new DomainException(DomainErrorCode.Validation, "Membership locale must be 'ru' or 'en'.");
				}

				if (!Enum.IsDefined(status))
				{
						throw new DomainException(DomainErrorCode.Validation, "Unknown membership status.");
				}

				if (status == MembershipStatus.Active)
				{
						if (string.IsNullOrWhiteSpace(activeConsentVersion) || activeConsentVersion.Length > 64 ||
								!adultConfirmed || !privacyAcknowledged ||
								string.IsNullOrWhiteSpace(privacyVersion) || privacyVersion.Length > 64 ||
								joinedAtUtc is null)
						{
								throw new DomainException(DomainErrorCode.Validation, "Active membership requires confirmed adult consent, privacy acknowledgement and join time.");
						}
				}

				if (exitedAtUtc.HasValue != (status == MembershipStatus.Exited))
				{
						throw new DomainException(DomainErrorCode.Validation, "Exited membership must have an exit time and non-exited membership cannot have one.");
				}

				if (status == MembershipStatus.Invited && joinedAtUtc is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "Invited membership cannot already be joined.");
				}

				Order = order;
				Status = status;
				ActiveConsentVersion = activeConsentVersion;
				AdultConfirmed = adultConfirmed;
				PrivacyAcknowledged = privacyAcknowledged;
				PrivacyVersion = privacyVersion;
				Locale = locale;
				JoinedAtUtc = joinedAtUtc;
				ExitedAtUtc = exitedAtUtc;
		}

		public string UserName { get; }
		public string ParticipantId { get; }
		public string DisplayNameRu { get; }
		public string DisplayNameEn { get; }
		public int Order { get; }
		public MembershipStatus Status { get; }
		public string? ActiveConsentVersion { get; }
		public bool AdultConfirmed { get; }
		public bool PrivacyAcknowledged { get; }
		public string? PrivacyVersion { get; }
		public string Locale { get; }
		public DateTimeOffset? JoinedAtUtc { get; }
		public DateTimeOffset? ExitedAtUtc { get; }
		public bool IsActive => Status == MembershipStatus.Active && AdultConfirmed && PrivacyAcknowledged;

		public static WorldMembership CreateActive(
				string userName,
				string participantId,
				string displayNameRu,
				string displayNameEn,
				int order,
				string activeConsentVersion,
				string privacyVersion,
				string locale,
				DateTimeOffset joinedAtUtc) =>
				new(
						userName,
						participantId,
						displayNameRu,
						displayNameEn,
						order,
						MembershipStatus.Active,
						activeConsentVersion,
						true,
						true,
						privacyVersion,
						locale,
						joinedAtUtc,
						null);

		public static WorldMembership Restore(
				string userName,
				string participantId,
				string displayNameRu,
				string displayNameEn,
				int order,
				MembershipStatus status,
				string? activeConsentVersion,
				bool adultConfirmed,
				bool privacyAcknowledged,
				string? privacyVersion,
				string locale,
				DateTimeOffset? joinedAtUtc,
				DateTimeOffset? exitedAtUtc) =>
				new(
						userName,
						participantId,
						displayNameRu,
						displayNameEn,
						order,
						status,
						activeConsentVersion,
						adultConfirmed,
						privacyAcknowledged,
						privacyVersion,
						locale,
						joinedAtUtc,
						exitedAtUtc);

		public WorldMembership Exit(DateTimeOffset exitedAtUtc)
		{
				if (!IsActive)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only active chapter members can exit.");
				}

				return new(
						UserName,
						ParticipantId,
						DisplayNameRu,
						DisplayNameEn,
						Order,
						MembershipStatus.Exited,
						ActiveConsentVersion,
						AdultConfirmed,
						PrivacyAcknowledged,
						PrivacyVersion,
						Locale,
						JoinedAtUtc,
						exitedAtUtc);
		}
}
