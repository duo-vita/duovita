namespace DuoVita.Domain;

public enum FinishRequestStatus
{
		Pending = 1,
		Agreed = 2,
		Completed = 3,
		Withdrawn = 4,
		Cancelled = 5,
}

/// <summary>A consent request bound to one exact immutable recap/version.</summary>
public sealed class FinishRequest
{
		private FinishRequest(
				Guid finishRequestId,
				string worldId,
				long recapVersion,
				string recapHash,
				string requestedBy,
				string? secondAgreedBy,
				FinishRequestStatus status,
				string recapSnapshotJson,
				DateTimeOffset requestedAtUtc,
				DateTimeOffset? resolvedAtUtc)
		{
				if (finishRequestId == Guid.Empty)
				{
						throw new DomainException(DomainErrorCode.Validation, "Finish request id is required.");
				}

				WorldId = DomainValue.RequireText(worldId, nameof(worldId), World.MaxWorldIdLength);
				RecapHash = DomainValue.RequireHash(recapHash, nameof(recapHash));
				if (recapVersion < 1)
				{
						throw new DomainException(DomainErrorCode.Validation, "Finish recap version must be positive.");
				}

				RequestedBy = DomainValue.RequireText(requestedBy, nameof(requestedBy), WorldMembership.MaxParticipantIdLength);
				if (secondAgreedBy is not null)
				{
						secondAgreedBy = DomainValue.RequireText(secondAgreedBy, nameof(secondAgreedBy), WorldMembership.MaxParticipantIdLength);
						if (string.Equals(secondAgreedBy, RequestedBy, StringComparison.Ordinal))
						{
								throw new DomainException(DomainErrorCode.Validation, "The two finish agreements must come from different participants.");
						}
				}

				if (!Enum.IsDefined(status))
				{
						throw new DomainException(DomainErrorCode.Validation, "Unknown finish request status.");
				}

				RecapSnapshotJson = DomainValue.RequireText(recapSnapshotJson, nameof(recapSnapshotJson), 100_000);
				if (status == FinishRequestStatus.Pending && secondAgreedBy is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "A pending finish request cannot already have a second agreement.");
				}

				if (status is FinishRequestStatus.Agreed or FinishRequestStatus.Completed && secondAgreedBy is null)
				{
						throw new DomainException(DomainErrorCode.Validation, "An agreed or completed finish request requires the second participant.");
				}

				if (status is FinishRequestStatus.Agreed or FinishRequestStatus.Completed or FinishRequestStatus.Withdrawn or FinishRequestStatus.Cancelled &&
						resolvedAtUtc is null)
				{
						throw new DomainException(DomainErrorCode.Validation, "A resolved finish request requires a resolution timestamp.");
				}

				if (status == FinishRequestStatus.Pending && resolvedAtUtc is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "A pending finish request cannot be resolved.");
				}

				FinishRequestId = finishRequestId;
				RecapVersion = recapVersion;
				SecondAgreedBy = secondAgreedBy;
				Status = status;
				RequestedAtUtc = requestedAtUtc;
				ResolvedAtUtc = resolvedAtUtc;
		}

		public Guid FinishRequestId { get; }
		public string WorldId { get; }
		public long RecapVersion { get; }
		public string RecapHash { get; }
		public string RequestedBy { get; }
		public string? SecondAgreedBy { get; }
		public FinishRequestStatus Status { get; }
		public string RecapSnapshotJson { get; }
		public DateTimeOffset RequestedAtUtc { get; }
		public DateTimeOffset? ResolvedAtUtc { get; }

		public static FinishRequest Create(
				Guid finishRequestId,
				string worldId,
				long recapVersion,
				string recapHash,
				string requestedBy,
				string recapSnapshotJson,
				DateTimeOffset requestedAtUtc) =>
				new(finishRequestId, worldId, recapVersion, recapHash, requestedBy, null,
						FinishRequestStatus.Pending, recapSnapshotJson, requestedAtUtc, null);

		public static FinishRequest Restore(
				Guid finishRequestId,
				string worldId,
				long recapVersion,
				string recapHash,
				string requestedBy,
				string? secondAgreedBy,
				FinishRequestStatus status,
				string recapSnapshotJson,
				DateTimeOffset requestedAtUtc,
				DateTimeOffset? resolvedAtUtc) =>
				new(finishRequestId, worldId, recapVersion, recapHash, requestedBy, secondAgreedBy,
						status, recapSnapshotJson, requestedAtUtc, resolvedAtUtc);

		public bool MatchesRecap(long version, string hash) =>
				Status == FinishRequestStatus.Pending &&
				RecapVersion == version &&
				string.Equals(RecapHash, hash, StringComparison.Ordinal);

		public FinishRequest Agree(string participantId, DateTimeOffset agreedAtUtc)
		{
				if (Status != FinishRequestStatus.Pending)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only a pending finish request can receive the second agreement.");
				}

				participantId = DomainValue.RequireText(participantId, nameof(participantId), WorldMembership.MaxParticipantIdLength);
				if (string.Equals(participantId, RequestedBy, StringComparison.Ordinal))
				{
						throw new DomainException(DomainErrorCode.Conflict, "The requester cannot supply the second finish agreement.");
				}

				return new FinishRequest(
						FinishRequestId,
						WorldId,
						RecapVersion,
						RecapHash,
						RequestedBy,
						participantId,
						FinishRequestStatus.Agreed,
						RecapSnapshotJson,
						RequestedAtUtc,
						agreedAtUtc);
		}

		public FinishRequest Complete()
		{
				if (Status != FinishRequestStatus.Agreed)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only an agreed finish request can complete.");
				}

				return new FinishRequest(
						FinishRequestId,
						WorldId,
						RecapVersion,
						RecapHash,
						RequestedBy,
						SecondAgreedBy,
						FinishRequestStatus.Completed,
						RecapSnapshotJson,
						RequestedAtUtc,
						ResolvedAtUtc);
		}

		public FinishRequest Withdraw(DateTimeOffset withdrawnAtUtc)
		{
				if (Status != FinishRequestStatus.Pending)
				{
						throw new DomainException(DomainErrorCode.Conflict, "Only a pending finish request can be withdrawn.");
				}

				return WithTerminalStatus(FinishRequestStatus.Withdrawn, withdrawnAtUtc);
		}

		public FinishRequest Cancel(DateTimeOffset cancelledAtUtc)
		{
				if (Status is FinishRequestStatus.Completed or FinishRequestStatus.Withdrawn or FinishRequestStatus.Cancelled or FinishRequestStatus.Agreed)
				{
						throw new DomainException(DomainErrorCode.Conflict, "A terminal finish request cannot be cancelled.");
				}

				return WithTerminalStatus(FinishRequestStatus.Cancelled, cancelledAtUtc);
		}

		private FinishRequest WithTerminalStatus(FinishRequestStatus status, DateTimeOffset resolvedAtUtc) =>
				new(
						FinishRequestId,
						WorldId,
						RecapVersion,
						RecapHash,
						RequestedBy,
						SecondAgreedBy,
						status,
						RecapSnapshotJson,
						RequestedAtUtc,
						resolvedAtUtc);
}
