using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DuoVita.Infrastructure.Identity;

/// <summary>
/// Database-backed synthetic identity directory. Four fixed demo identities are seeded by migration;
/// no passwords, no real identities, no secrets. Results are cached briefly to keep auth cheap.
/// </summary>
public sealed class SyntheticUserDirectory(DuoVitaDbContext dbContext, IMemoryCache cache) : ISyntheticUserDirectory
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);
    private const string CacheKey = "synthetic-users";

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

        cache.Set(CacheKey, users, CacheDuration);
        return users;
    }
}
