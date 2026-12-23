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

    /// <summary>Terminal-contact prevention (exit or block): both participants lose all contact paths.</summary>
    public DateTimeOffset? ContactPreventedAtUtc { get; set; }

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

/// <summary>Feature #52 pair-scoped text message. Content is removed by retention (FR-111).</summary>
public sealed class ChapterMessageEntity
{
    public Guid MessageId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    /// <summary>Grain-assigned authoritative order inside the chapter.</summary>
    public long Seq { get; set; }

    public string SenderUserName { get; set; } = string.Empty;

    public string SenderParticipantId { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>
/// Participant report with minimal evidence (ids, reason, reporter, timestamps). No foreign key to
/// the world: chapter deletion keeps the minimal report record (FR-111).
/// </summary>
public sealed class ChapterReportEntity
{
    public Guid ReportId { get; set; }

    public string WorldId { get; set; } = string.Empty;

    public string ReporterUserName { get; set; } = string.Empty;

    public string ReporterParticipantId { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    /// <summary>Referenced message ids (JSON array). Never full transcripts.</summary>
    public string MessageIdsJson { get; set; } = "[]";

    public string Status { get; set; } = "submitted";

    public string? DecisionNote { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? ResolvedAtUtc { get; set; }

    public string? ResolvedBy { get; set; }
}

/// <summary>Operator audit trail entry (FR-110). Ids only, never message content.</summary>
public sealed class OperatorAuditEntryEntity
{
    public Guid AuditEntryId { get; set; }

    public string ActorUserName { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string SubjectId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>
/// Feature #54 optional private post-completion feedback (FR-301). One ACTIVE answer per
/// participant per chapter; resubmission supersedes the previous row. Stored pseudonymously: no
/// user name, no free text — only the approved choice enum. No foreign key to the world so the
/// retention/deletion path can reduce the record without dangling references (FR-307).
/// </summary>
public sealed class ChapterFeedbackAnswerEntity
{
    public Guid AnswerId { get; set; }

    public string ChapterId { get; set; } = string.Empty;

    /// <summary>Salted pseudonymous hash of the participant identity (FR-304); never the user name.</summary>
    public string ParticipantRef { get; set; } = string.Empty;

    /// <summary>Approved choice enum value (another_chapter / not_now).</summary>
    public string Choice { get; set; } = string.Empty;

    public DateTimeOffset SubmittedAtUtc { get; set; }

    public DateTimeOffset RetentionClosesAtUtc { get; set; }

    /// <summary>Non-null once a newer answer from the same participant replaced this one.</summary>
    public DateTimeOffset? SupersededAtUtc { get; set; }

    public bool SupersededPrevious { get; set; }

    /// <summary>Request idempotency key; the same key replays the stored answer instead of a new row.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;
}

/// <summary>
/// Feature #54 pseudonymous product event (FR-303/304/305). Payload JSON is constrained to the
/// approved fields of its vocabulary entry; day granularity only; idempotencyKey unique so
/// outbox replays collapse to exactly one row.
/// </summary>
public sealed class ProductEventEntity
{
    public Guid EventId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public string? ChapterId { get; set; }

    public string EventName { get; set; } = string.Empty;

    /// <summary>Pseudonymous synthetic participant reference; null for pair-level events.</summary>
    public string? ParticipantRef { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }

    public DateOnly OccurredDayUtc { get; set; }

    public string PayloadJson { get; set; } = "{}";
}

