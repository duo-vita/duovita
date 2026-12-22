using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class ChapterReadModelPrivacyTests : IAsyncLifetime
{
    private const string WorldId = "first-home-alice-bob";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public async Task DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task ChapterProjection_OmitsUnrevealedPartnerWishAndRevealsAuthoredWishesAtomically()
    {
        await MigrateAsync();
        var now = DateTimeOffset.UtcNow;

        await using (var dbContext = CreateContext())
        {
            var store = new WorldStateStore(dbContext);
            var world = Assert.IsType<World>(await store.LoadAsync(WorldId, CancellationToken.None));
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
            Assert.Equal(
                    WorldCommitStatus.Committed,
                    (await store.CommitAsync(new WorldCommit(world, 1, null, null, null), CancellationToken.None)).Status);
        }

        await using (var dbContext = CreateContext())
        {
            var readModel = new WorldReadModel(dbContext);
            var aliceView = Assert.IsType<ChapterReadView>(
                    await readModel.GetChapterAsync(WorldId, "alice", CancellationToken.None));
            var bobView = Assert.IsType<ChapterReadView>(
                    await readModel.GetChapterAsync(WorldId, "bob", CancellationToken.None));

            Assert.Equal(["table-kitchen"], aliceView.Self.Wish!.SelectionIds);
            Assert.Null(bobView.Self.Wish);
            Assert.True(bobView.Partner!.HasSubmittedWishes);
            Assert.Equal("submitted", bobView.Partner.WishStatus);
            Assert.Empty(bobView.RevealedWishes);
            Assert.Empty(aliceView.RevealedWishes);
            Assert.Null(await readModel.GetChapterAsync(WorldId, "mallory", CancellationToken.None));
        }

        await using (var dbContext = CreateContext())
        {
            var store = new WorldStateStore(dbContext);
            var world = Assert.IsType<World>(await store.LoadAsync(WorldId, CancellationToken.None));
            var expectedVersion = world.Version;
            world.SubmitWishes(
                    "bob",
                    WishSubmission.CreateDraft(
                            "participant-bob",
                            [],
                            true,
                            new Dictionary<string, WishReason>()),
                    world.Version,
                    now.AddSeconds(2));
            Assert.Equal(
                    WorldCommitStatus.Committed,
                    (await store.CommitAsync(new WorldCommit(world, expectedVersion, null, null, null), CancellationToken.None)).Status);
        }

        await using (var dbContext = CreateContext())
        {
            var readModel = new WorldReadModel(dbContext);
            var aliceView = Assert.IsType<ChapterReadView>(
                    await readModel.GetChapterAsync(WorldId, "alice", CancellationToken.None));
            var bobView = Assert.IsType<ChapterReadView>(
                    await readModel.GetChapterAsync(WorldId, "bob", CancellationToken.None));

            Assert.Equal(2, aliceView.RevealedWishes.Count);
            Assert.Equal(2, bobView.RevealedWishes.Count);
            Assert.Equal(
                    aliceView.RevealedWishes.Select(wish => wish.ParticipantId),
                    bobView.RevealedWishes.Select(wish => wish.ParticipantId));
            Assert.All(aliceView.RevealedWishes, wish => Assert.Equal("revealed", wish.Status));
        }
    }

    [Fact]
    public async Task EndedChapter_DoesNotExposeFormerPartnerPrivateState()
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
                        ["bed"],
                        false,
                        new Dictionary<string, WishReason> { ["bed"] = WishReason.Comfort }),
                world.Version,
                now);
        world.Exit("alice", world.Version, now.AddSeconds(1));
        Assert.Equal(
                WorldCommitStatus.Committed,
                (await store.CommitAsync(new WorldCommit(world, 1, null, null, null), CancellationToken.None)).Status);

        await using var verify = CreateContext();
        var readModel = new WorldReadModel(verify);
        Assert.Null(await readModel.GetChapterAsync(WorldId, "alice", CancellationToken.None));
        Assert.Null(await readModel.GetChapterAsync(WorldId, "bob", CancellationToken.None));
        Assert.Null(await readModel.GetChapterMembershipAsync(WorldId, "bob", CancellationToken.None));
    }

    [Fact]
    public async Task InvitationQueries_AreActorScopedAndNeverProjectTokenMaterial()
    {
        await MigrateAsync();
        var invitationId = Guid.NewGuid();
        var tokenHash = new string('a', 64);

        await using (var dbContext = CreateContext())
        {
            dbContext.SyntheticPairInvitations.Add(new SyntheticPairInvitationEntity
            {
                InvitationId = invitationId,
                InviterUserName = "alice",
                InviteeUserName = "bob",
                PairKey = "alice\u001fbob",
                TokenHash = tokenHash,
                Status = "pending",
                ScenarioDefinitionId = "first-home",
                ScenarioDefinitionVersion = 1,
                InviterAdultConfirmed = true,
                InviterPrivacyAcknowledged = true,
                InviterPrivacyVersion = "privacy-v1",
                InviterLocale = "ru",
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10),
                CreatedAtUtc = DateTimeOffset.UtcNow,
            });
            await dbContext.SaveChangesAsync();
        }

        await using var verify = CreateContext();
        var readModel = new WorldReadModel(verify);
        var invitation = Assert.IsType<PairInvitationReadView>(
                await readModel.GetInvitationAsync(invitationId, "bob", CancellationToken.None));
        Assert.Equal(invitationId, invitation.InvitationId);
        Assert.NotNull(await readModel.FindInvitationByTokenHashAsync(tokenHash, "bob", CancellationToken.None));
        Assert.Null(await readModel.GetInvitationAsync(invitationId, "mallory", CancellationToken.None));
        Assert.Null(await readModel.FindInvitationByTokenHashAsync(tokenHash, "alice", CancellationToken.None));
        Assert.Single(await readModel.ListInvitationsAsync("alice", CancellationToken.None));
        Assert.DoesNotContain(
                typeof(PairInvitationReadView).GetProperties(),
                property => property.Name.Contains("Token", StringComparison.OrdinalIgnoreCase));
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
