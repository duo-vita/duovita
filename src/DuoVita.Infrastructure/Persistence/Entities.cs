using System.ComponentModel.DataAnnotations;

namespace DuoVita.Infrastructure.Persistence;

public sealed class WorldEntity
{
    public string WorldId { get; set; } = string.Empty;

    [ConcurrencyCheck]
    public long Version { get; set; }

    public string? ScenarioDefinitionId { get; set; }

    public int? ScenarioDefinitionVersion { get; set; }

    public string? ScenarioSnapshotHash { get; set; }

    public string? ScenarioSnapshotJson { get; set; }

    public string? Lifecycle { get; set; }

    public long Budget { get; set; }

    public string Currency { get; set; } = "DV";

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public DateTimeOffset? EndedAtUtc { get; set; }

    public string? EndedByParticipantId { get; set; }

    public List<WorldParticipantEntity> Participants { get; set; } = [];

    public List<WorldInventoryEntity> Inventory { get; set; } = [];

    public List<WorldWishEntity> Wishes { get; set; } = [];

    public ChapterFinishRequestEntity? FinishRequest { get; set; }

    public ChapterKeepsakeEntity? Keepsake { get; set; }
}

public sealed class WorldParticipantEntity
{
    public string WorldId { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string? ParticipantId { get; set; }

    public int Order { get; set; }

    public string DisplayNameRu { get; set; } = string.Empty;

    public string DisplayNameEn { get; set; } = string.Empty;

    public string? MembershipStatus { get; set; }

    public string? ActiveConsentVersion { get; set; }

    public bool? AdultConfirmed { get; set; }

    public bool? PrivacyAcknowledged { get; set; }

    public string? PrivacyVersion { get; set; }

    public string? Locale { get; set; }

    public DateTimeOffset? JoinedAtUtc { get; set; }

    public DateTimeOffset? ExitedAtUtc { get; set; }
}

public sealed class WorldInventoryEntity
{
    public string WorldId { get; set; } = string.Empty;

    public string ItemId { get; set; } = string.Empty;

    public int Quantity { get; set; }
}

public sealed class PurchaseEntity
{
    public Guid PurchaseId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    public string ItemId { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public long UnitCost { get; set; }

    public long TotalCost { get; set; }

    public string Status { get; set; } = "proposed";

    public string ProposedBy { get; set; } = string.Empty;

    public string? ConfirmedBy { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ConfirmedAtUtc { get; set; }

    public long Version { get; set; }

    public long? ExpectedWorldVersion { get; set; }

    public string? ResolvedBy { get; set; }

    public DateTimeOffset? ResolvedAtUtc { get; set; }

    public string? Resolution { get; set; }
}

public sealed class WorldWishEntity
{
    public string WorldId { get; set; } = string.Empty;

    public string ParticipantId { get; set; } = string.Empty;

    public string SelectionIdsJson { get; set; } = "[]";

    public bool ReserveBudget { get; set; }

    public string ReasonsJson { get; set; } = "{}";

    public string Status { get; set; } = string.Empty;

    public long DraftVersion { get; set; }

    public DateTimeOffset? SubmittedAtUtc { get; set; }

    public DateTimeOffset? RevealedAtUtc { get; set; }
}

public sealed class ChapterFinishRequestEntity
{
    public Guid FinishRequestId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    public long RecapVersion { get; set; }

    public string RecapHash { get; set; } = string.Empty;

    public string RequestedByParticipantId { get; set; } = string.Empty;

    public string? SecondAgreedByParticipantId { get; set; }

    public string Status { get; set; } = string.Empty;

    public string RecapSnapshotJson { get; set; } = string.Empty;

    public DateTimeOffset RequestedAtUtc { get; set; }

    public DateTimeOffset? ResolvedAtUtc { get; set; }
}

public sealed class ChapterKeepsakeEntity
{
    public Guid KeepsakeId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    public long FinalVersion { get; set; }

    public string FinalStateHash { get; set; } = string.Empty;

    public long Balance { get; set; }

    public string InventorySnapshotJson { get; set; } = "{}";

    public string TitleRu { get; set; } = string.Empty;

    public string TitleEn { get; set; } = string.Empty;

    public string ThumbnailReference { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class OutboxEventEntity
{
    public Guid EventId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = string.Empty;

    public DateTimeOffset OccurredAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? PublishedAtUtc { get; set; }

    /// <summary>When a failed delivery was last attempted; OccurredAtUtc keeps the original ordering.</summary>
    public DateTimeOffset? LastAttemptUtc { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}

public sealed class IdempotencyEntity
{
    public string WorldId { get; set; } = string.Empty;

    public string Operation { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    /// <summary>Participant whose request recorded this key; null only for rows written before actor scoping.</summary>
    public string? Actor { get; set; }

    /// <summary>Canonical hash of the request (item, quantity, note, actor or purchase id, actor); see IdempotencyFingerprint.</summary>
    public string? RequestFingerprint { get; set; }

    public string ResponseJson { get; set; } = string.Empty;

    public int StatusCode { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class SyntheticPairInvitationEntity
{
    public Guid InvitationId { get; set; }

    public string InviterUserName { get; set; } = string.Empty;

    public string InviteeUserName { get; set; } = string.Empty;

    public string PairKey { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public string ScenarioDefinitionId { get; set; } = string.Empty;

    public int ScenarioDefinitionVersion { get; set; }

    public bool InviterAdultConfirmed { get; set; }

    public bool InviterPrivacyAcknowledged { get; set; }

    public string InviterPrivacyVersion { get; set; } = string.Empty;

    public string InviterLocale { get; set; } = string.Empty;

    public bool? InviteeAdultConfirmed { get; set; }

    public bool? InviteePrivacyAcknowledged { get; set; }

    public string? InviteePrivacyVersion { get; set; }

    public string? InviteeLocale { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ResolvedAtUtc { get; set; }

    public string? CreatedWorldId { get; set; }
}

public sealed class SyntheticUserEntity
{
    public string UserName { get; set; } = string.Empty;

    public string DisplayNameRu { get; set; } = string.Empty;

    public string DisplayNameEn { get; set; } = string.Empty;

    public string Roles { get; set; } = string.Empty;

    public string? WorldId { get; set; }
}

