using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Store-level atomicity proof for the single durable writer: the world version, purchase row,
/// outbox event and idempotency entry are written in ONE PostgreSQL transaction. A fault injected
/// into the last write of the transaction must leave the database exactly as it was.
/// </summary>
public sealed class WorldStateStoreAtomicityTests : IAsyncLifetime
{
    private const string WorldId = "demo-world-1";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task SuccessfulCommit_WritesWorldPurchaseOutboxAndIdempotencyTogether()
    {
        await MigrateAsync();
        var purchaseId = Guid.NewGuid();

        var (expectedVersion, _) = await ProposeThroughStoreAsync(purchaseId, "purchaseProposed", "key-ok");

        await using var verify = CreateContext();
        Assert.Equal(expectedVersion + 1, (await SingleWorldAsync(verify)).Version);
        Assert.Equal(1L, await verify.Purchases.CountAsync(purchase => purchase.PurchaseId == purchaseId));
        Assert.Equal(1L, await verify.OutboxEvents.CountAsync(outbox => outbox.WorldId == WorldId));
        Assert.Equal(1L, await verify.IdempotencyKeys.CountAsync(key =>
            key.WorldId == WorldId
            && key.Operation == "propose"
            && key.Key == "key-ok"));
    }

    [Fact]
    public async Task FaultInjectedIntoOutboxWrite_RollsBackWorldPurchaseAndIdempotency()
    {
        await MigrateAsync();
        var purchaseId = Guid.NewGuid();

        var (expectedVersion, expectedBudget) = await ProposeThroughStoreAsync(
            purchaseId,
            // OutboxEvents.Type is varchar(32); this violates the column and fails the INSERT,
            // which is the last statement of the transaction.
            new string('x', 40),
            "key-fault");

        await using var verify = CreateContext();
        var world = await SingleWorldAsync(verify);
        Assert.Equal(expectedVersion, world.Version);
        Assert.Equal(expectedBudget, world.Budget);
        Assert.False(await verify.Purchases.AnyAsync(purchase => purchase.PurchaseId == purchaseId));
        Assert.False(await verify.OutboxEvents.AnyAsync(outbox => outbox.WorldId == WorldId));
        Assert.False(await verify.IdempotencyKeys.AnyAsync(key => key.WorldId == WorldId));
    }

    /// <summary>Proposes through the real store; returns the version and budget observed before the commit.</summary>
    private async Task<(long Version, long Budget)> ProposeThroughStoreAsync(
        Guid purchaseId,
        string outboxType,
        string idempotencyKey)
    {
        await using var dbContext = CreateContext();
        var store = new WorldStateStore(dbContext);
        var world = await store.LoadAsync(WorldId, CancellationToken.None);
        Assert.NotNull(world);

        var expectedVersion = world.Version;
        var expectedBudget = world.Budget;
        var now = DateTimeOffset.UtcNow;
        var purchase = world.Propose(purchaseId, Catalog.Flowers, 1, null, "alice", now);

        var commit = new WorldCommit(
            world,
            expectedVersion,
            purchase,
            new OutboxEventRecord(Guid.NewGuid(), WorldId, outboxType, "{}", now),
            new IdempotencyRecord(WorldId, "propose", idempotencyKey, "alice", "fingerprint", "{}", 201, now));

        if (outboxType.Length > 32)
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                store.CommitAsync(commit, CancellationToken.None));
        }
        else
        {
            var result = await store.CommitAsync(commit, CancellationToken.None);
            Assert.Equal(WorldCommitStatus.Committed, result.Status);
        }

        return (expectedVersion, expectedBudget);
    }

    private async Task MigrateAsync()
    {
        await using var setup = CreateContext();
        await setup.Database.MigrateAsync();
    }

    private DuoVitaDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<DuoVitaDbContext>()
            .UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
            .Options);

    private static Task<WorldEntity> SingleWorldAsync(DuoVitaDbContext dbContext) =>
        dbContext.Worlds.AsNoTracking().SingleAsync(world => world.WorldId == WorldId);
}
