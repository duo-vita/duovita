namespace DuoVita.Domain;

/// <summary>Stable domain error codes mapped to HTTP problem statuses by the API boundary.</summary>
public enum DomainErrorCode
{
    Validation,
    Unauthorized,
    NotFound,
    Forbidden,
    Conflict,
}

/// <summary>Framework-independent domain rule violation.</summary>
public sealed class DomainException : Exception
{
    public DomainException(DomainErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    public DomainErrorCode Code { get; }
}
