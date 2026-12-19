using System.ComponentModel.DataAnnotations;

namespace DuoVita.Infrastructure.Persistence;

public sealed class WorldEntity
{
    public string WorldId { get; set; } = string.Empty;

    [ConcurrencyCheck]
    public long Version { get; set; }

    public long Budget { get; set; }

    public string Currency { get; set; } = "DV";

    public DateTimeOffset CreatedAtUtc { get; set; }

    public List<WorldParticipantEntity> Participants { get; set; } = [];

    public List<WorldInventoryEntity> Inventory { get; set; } = [];
}

public sealed class WorldParticipantEntity
{
    public string WorldId { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public int Order { get; set; }

    public string DisplayNameRu { get; set; } = string.Empty;

    public string DisplayNameEn { get; set; } = string.Empty;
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

public sealed class SyntheticUserEntity
{
    public string UserName { get; set; } = string.Empty;

    public string DisplayNameRu { get; set; } = string.Empty;

    public string DisplayNameEn { get; set; } = string.Empty;

    public string Roles { get; set; } = string.Empty;

    public string? WorldId { get; set; }
}

