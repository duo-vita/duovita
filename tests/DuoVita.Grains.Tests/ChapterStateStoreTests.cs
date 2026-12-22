using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class ChapterStateStoreTests : IAsyncLifetime
{
    private const string WorldId = "first-home-alice-bob";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task CommitAndReload_RestoresTheFullChapterAggregate()
    {
        await MigrateAsync();
        var now = DateTimeOffset.UtcNow;

        await using var dbContext = CreateContext();
        var store = new WorldStateStore(dbContext);
        var world = Assert.IsType<World>(await store.LoadAsync(WorldId, CancellationToken.None));
        var initialVersion = world.Version;

        world.BeginChapterWishes("alice", world.Version, now);
        world.SubmitWishes(
                "alice",
                WishSubmission.CreateDraft(
                        "participant-alice",
                        ["table-kitchen"],
                        false,
                        new Dictionary<string, WishReason> { ["table-kitchen"] = WishReason.Practical }),
                world.Version,
                now.AddSeconds(1));
        world.SubmitWishes(
                "bob",
                WishSubmission.CreateDraft(
                        "participant-bob",
                        [],
                        true,
                        new Dictionary<string, WishReason>()),
                world.Version,
                now.AddSeconds(2));
        var proposal = world.ProposeChapter(
                Guid.NewGuid(), "table-kitchen", 1, 200, "alice", world.Version, now.AddSeconds(3));
        var purchase = world.ConfirmChapter(proposal.ProposalId, "bob", world.Version, now.AddSeconds(4));
        var finish = world.RequestFinish(Guid.NewGuid(), "alice", world.Version, now.AddSeconds(5));
        var keepsake = world.AgreeChapterFinish(
                finish.FinishRequestId,
                "bob",
                world.Version,
                Guid.NewGuid(),
                "private://chapters/first-home-alice-bob/keepsake",
                now.AddSeconds(6));

        var commit = await store.CommitAsync(
                new WorldCommit(
                        world,
                        initialVersion,
                        purchase,
                        new OutboxEventRecord(Guid.NewGuid(), WorldId, "chapterCompleted", "{}", now.AddSeconds(6)),
                        new IdempotencyRecord(
                                WorldId,
                                "finish",
                                "full-chapter-key",
                                "bob",
                                "full-chapter-fingerprint",
                                "{}",
                                200,
                                now.AddSeconds(6))),
                CancellationToken.None);

        Assert.Equal(WorldCommitStatus.Committed, commit.Status);

        await using var verify = CreateContext();
        var restored = Assert.IsType<World>(await new WorldStateStore(verify).LoadAsync(WorldId, CancellationToken.None));
        Assert.Equal(ChapterLifecycle.Completed, restored.Lifecycle);
        Assert.Equal(2, restored.Memberships.Count);
        Assert.All(restored.Memberships, membership => Assert.True(membership.IsActive));
        Assert.Equal(2, restored.Wishes.Count);
        Assert.All(restored.Wishes.Values, wish => Assert.Equal(WishSubmissionStatus.Revealed, wish.Status));
        var restoredProposal = Assert.Single(restored.ChapterProposals);
        Assert.Equal(ProposalStatus.Confirmed, restoredProposal.Status);
        Assert.Equal("bob", restoredProposal.ResolvedBy);
        Assert.NotNull(restored.FinishRequest);
        Assert.Equal(FinishRequestStatus.Completed, restored.FinishRequest!.Status);
        Assert.Equal(keepsake.KeepsakeId, restored.Keepsake!.KeepsakeId);
        Assert.Equal(800, restored.Budget);
        Assert.Equal(1, restored.Inventory["table-kitchen"]);
        Assert.Equal(keepsake.FinalVersion, restored.Version);
        Assert.Equal(2, await verify.WorldWishes.CountAsync(wish => wish.WorldId == WorldId));
        Assert.Equal(1, await verify.ChapterFinishRequests.CountAsync(row => row.WorldId == WorldId));
        Assert.Equal(1, await verify.ChapterKeepsakes.CountAsync(row => row.WorldId == WorldId));
        Assert.Equal(1, await verify.OutboxEvents.CountAsync(row => row.WorldId == WorldId));
        Assert.Equal(1, await verify.IdempotencyKeys.CountAsync(row => row.WorldId == WorldId));
    }

    [Fact]
    public async Task FaultDuringOutboxWrite_RollsBackAllChapterChildrenAndIdempotency()
    {
        await MigrateAsync();
        var now = DateTimeOffset.UtcNow;

        await using var dbContext = CreateContext();
        var store = new WorldStateStore(dbContext);
        var world = Assert.IsType<World>(await store.LoadAsync(WorldId, CancellationToken.None));
        world.BeginChapterWishes("alice", world.Version, now);
        world.SubmitWishes(
                "alice",
                WishSubmission.CreateDraft(
                        "participant-alice",
                        ["sofa"],
                        false,
                        new Dictionary<string, WishReason> { ["sofa"] = WishReason.Comfort }),
                world.Version,
                now);

        var commit = new WorldCommit(
                world,
                1,
                null,
                new OutboxEventRecord(Guid.NewGuid(), WorldId, new string('x', 40), "{}", now),
                new IdempotencyRecord(
                        WorldId,
                        "wishes",
                        "rollback-key",
                        "alice",
                        "rollback-fingerprint",
                        "{}",
                        200,
                        now));

        await Assert.ThrowsAsync<DbUpdateException>(() => store.CommitAsync(commit, CancellationToken.None));

        await using var verify = CreateContext();
        Assert.Equal(1, (await verify.Worlds.SingleAsync(row => row.WorldId == WorldId)).Version);
        Assert.False(await verify.WorldWishes.AnyAsync(row => row.WorldId == WorldId));
        Assert.False(await verify.Purchases.AnyAsync(row => row.WorldId == WorldId));
        Assert.False(await verify.OutboxEvents.AnyAsync(row => row.WorldId == WorldId));
        Assert.False(await verify.IdempotencyKeys.AnyAsync(row => row.WorldId == WorldId));
    }

    private async Task MigrateAsync()
    {
        await using var dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
    }

    private DuoVitaDbContext CreateContext() => new(
            new DbContextOptionsBuilder<DuoVitaDbContext>()
                    .UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
                    .Options);
}
