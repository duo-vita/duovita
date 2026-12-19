namespace DuoVita.Application;

/// <summary>Application options for the world purchase flow.</summary>
public sealed class WorldOptions
{
    public const string SectionName = "World";

    /// <summary>How long a proposal may stay unconfirmed before overdue reconciliation expires it.</summary>
    public TimeSpan ProposalTtl { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Optimistic version retry attempts when another writer changed the world concurrently.</summary>
    public int MaxCommitRetries { get; set; } = 3;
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