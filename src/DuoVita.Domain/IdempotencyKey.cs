namespace DuoVita.Domain;

/// <summary>Client idempotency key (8-128 characters). Retries with the same key return the stored result.</summary>
public readonly record struct IdempotencyKey
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    private IdempotencyKey(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static IdempotencyKey Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException(DomainErrorCode.Validation, "Idempotency-Key header is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length is < MinLength or > MaxLength)
        {
            throw new DomainException(
                DomainErrorCode.Validation,
                $"Idempotency-Key must be {MinLength}-{MaxLength} characters.");
        }

        return new IdempotencyKey(trimmed);
    }

    public override string ToString() => Value;
}
