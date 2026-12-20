namespace DuoVita.Application;

/// <summary>A synthetic identity from the in-repository demo directory. Never real user data.</summary>
public sealed record SyntheticUser(
    string UserName,
    string DisplayNameRu,
    string DisplayNameEn,
    IReadOnlyList<string> Roles,
    string? WorldId)
{
    public bool HasRole(string role) => Roles.Contains(role, StringComparer.Ordinal);

    public bool IsAdmin => HasRole(SyntheticRoles.Admin);
}

public static class SyntheticRoles
{
    public const string Admin = "admin";
    public const string Participant = "participant";
}

public interface ISyntheticUserDirectory
{
    Task<SyntheticUser?> FindAsync(string userName, CancellationToken cancellationToken);

    Task<IReadOnlyList<SyntheticUser>> GetAllAsync(CancellationToken cancellationToken);
}
