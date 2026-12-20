namespace DuoVita.Application;

/// <summary>Authenticated synthetic session snapshot passed to application services.</summary>
public sealed record SessionContext(string? UserName, bool IsAuthenticated, bool IsAdmin)
{
    public static SessionContext Anonymous { get; } = new(null, false, false);

    public string RequireUserName()
    {
        if (!IsAuthenticated || string.IsNullOrWhiteSpace(UserName))
        {
            throw new Domain.DomainException(Domain.DomainErrorCode.Unauthorized, "Authentication required.");
        }

        return UserName;
    }

    public void RequireAdmin()
    {
        RequireUserName();
        if (!IsAdmin)
        {
            throw new Domain.DomainException(Domain.DomainErrorCode.Forbidden, "Admin role required.");
        }
    }
}
