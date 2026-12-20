namespace DuoVita.Application;

/// <summary>Application options for the world purchase flow.</summary>
public sealed class WorldOptions
{
    public const string SectionName = "World";

    /// <summary>How long a proposal may stay unconfirmed before overdue reconciliation expires it.</summary>
    public TimeSpan ProposalTtl { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Optimistic version retry attempts when another writer changed the world concurrently.</summary>
    public int MaxCommitRetries { get; set; } = 3;

    /// <summary>Overdue proposals processed per reconciliation tick.</summary>
    public int ReconciliationBatchSize { get; set; } = 50;

    /// <summary>Upper bound for the reconciliation back-off after consecutive failed ticks.</summary>
    public int ReconciliationMaxBackoffSeconds { get; set; } = 300;
}

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public bool Enabled { get; set; } = true;

    public int PollingIntervalMs { get; set; } = 1000;

    public int BatchSize { get; set; } = 50;

    public int MaxAttempts { get; set; } = 10;

    public int RetryBackoffSeconds { get; set; } = 30;
}

public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>"Mock" (default) or "MicrosoftExtensionsAI". Never calls an external provider in tests.</summary>
    public string Provider { get; set; } = "Mock";

    public int TimeoutSeconds { get; set; } = 5;

    public int MaxOutputTokens { get; set; } = 256;

    public int MaxInputCharacters { get; set; } = 4000;

    public string DefaultModelId { get; set; } = "duovita-mock";

    /// <summary>Maximum claim attempts per persisted AI job before it becomes terminally failed.</summary>
    public int MaxJobAttempts { get; set; } = 3;

    /// <summary>
    /// How long an in-progress job claim is honored; afterwards another worker may reclaim it. Must stay
    /// well above the worst-case job duration (TimeoutSeconds plus provider latency): a job that runs
    /// longer than its lease is reclaimed and consumes an attempt per reclaim even though it succeeds.
    /// </summary>
    public int JobLeaseSeconds { get; set; } = 300;
}

public static class DomainErrorCodeExtensions
{
    public static int ToHttpStatusCode(this Domain.DomainErrorCode code) => code switch
    {
        Domain.DomainErrorCode.Validation => 400,
        Domain.DomainErrorCode.Unauthorized => 401,
        Domain.DomainErrorCode.Forbidden => 403,
        Domain.DomainErrorCode.NotFound => 404,
        Domain.DomainErrorCode.Conflict => 409,
        _ => 500,
    };
}

/// <summary>
/// Synthetic authentication switch. The synthetic login endpoint mints sessions for seeded
/// demo identities (including admin) without a password, so it is only available in Development or
/// when the operator opts in explicitly with Auth:AllowSyntheticAuth=true.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public bool AllowSyntheticAuth { get; set; }
}

/// <summary>
/// Seeded synthetic identity directory cache. Role changes (for example an admin demotion) take effect
/// on the next request after at most CacheSeconds; 0 disables caching and makes revocation immediate.
/// </summary>
public sealed class IdentityOptions
{
    public const string SectionName = "Identity";

    public int CacheSeconds { get; set; } = 60;
}