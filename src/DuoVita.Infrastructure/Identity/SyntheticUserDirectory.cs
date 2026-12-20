using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace DuoVita.Infrastructure.Identity;

/// <summary>
/// Database-backed synthetic identity directory. Four fixed demo identities are seeded by migration;
/// no passwords, no real identities, no secrets. Results are cached for Identity:CacheSeconds (0 disables
/// caching) so role changes propagate on the next request after at most that interval.
/// </summary>
public sealed class SyntheticUserDirectory(
    DuoVitaDbContext dbContext,
    IMemoryCache cache,
    IOptions<IdentityOptions> identityOptions) : ISyntheticUserDirectory
{
    /// <summary>Cache key for the seeded identities; tests use it to observe directory changes immediately.</summary>
    public const string CacheKey = "synthetic-users";

    private TimeSpan? CacheDuration => identityOptions.Value.CacheSeconds > 0
        ? TimeSpan.FromSeconds(identityOptions.Value.CacheSeconds)
        : null;

    /// <summary>Drops the cached directory so the next lookup re-reads the seeded identities.</summary>
    public static void InvalidateCache(IMemoryCache cache) => cache.Remove(CacheKey);

    public async Task<SyntheticUser?> FindAsync(string userName, CancellationToken cancellationToken)
    {
        var users = await GetCachedAsync(cancellationToken);
        return users.FirstOrDefault(user =>
            string.Equals(user.UserName, userName, StringComparison.Ordinal));
    }

    public async Task<IReadOnlyList<SyntheticUser>> GetAllAsync(CancellationToken cancellationToken) =>
        await GetCachedAsync(cancellationToken);

    private async Task<IReadOnlyList<SyntheticUser>> GetCachedAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<SyntheticUser>? cached) && cached is not null)
        {
            return cached;
        }

        var entities = await dbContext.SyntheticUsers
            .AsNoTracking()
            .OrderBy(user => user.UserName)
            .ToListAsync(cancellationToken);

        var users = entities
            .Select(entity => new SyntheticUser(
                entity.UserName,
                entity.DisplayNameRu,
                entity.DisplayNameEn,
                entity.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                entity.WorldId))
            .ToList();

        if (CacheDuration is { } duration)
        {
            cache.Set(CacheKey, users, duration);
        }

        return users;
    }
}
