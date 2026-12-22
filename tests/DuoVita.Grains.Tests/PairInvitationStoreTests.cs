using System.Security.Cryptography;
using System.Text;
using DuoVita.Application;
using DuoVita.Infrastructure.Identity;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class PairInvitationStoreTests : IAsyncLifetime
{
		private const string ExpectedSnapshotHash = "3b899b16c9a5c9c97a85ab8d585c836a66b5fdd0b3308ab681f24c20fa4e82c7";
		private const string SeedWorldId = "first-home-alice-bob";

		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

		[Fact]
		public async Task Create_RejectsAnExistingActiveWorldForTheNormalizedPair()
		{
				await MigrateAsync();

				await using var dbContext = CreateContext();
				var store = new PairInvitationStore(dbContext);
				var result = await store.CreatePairInvitationAsync(CreateInvitation(), CancellationToken.None);

				Assert.Equal(PairInvitationStoreStatus.Conflict, result.Status);
				Assert.False(await dbContext.SyntheticPairInvitations.AnyAsync());
		}

		[Fact]
		public async Task ConcurrentCreate_AllowsExactlyOnePendingInvitationForTheNormalizedPair()
		{
				await MigrateAsync();
				await FinishSeededChapterAsync();
				var first = CreateInvitation();
				var second = CreateInvitation() with
				{
						InvitationId = Guid.NewGuid(),
						TokenHash = HashToken(new string('b', 64)),
				};

				var operations = new[] { first, second }.Select(async creation =>
				{
						await using var dbContext = CreateContext();
						return await new PairInvitationStore(dbContext)
								.CreatePairInvitationAsync(creation, CancellationToken.None);
				});
				var results = await Task.WhenAll(operations);

				Assert.Equal(1, results.Count(result => result.Status == PairInvitationStoreStatus.Succeeded));
				Assert.Equal(1, results.Count(result => result.Status == PairInvitationStoreStatus.Conflict));
				await using var verify = CreateContext();
				Assert.Equal(1, await verify.SyntheticPairInvitations.CountAsync(
						invitation => invitation.PairKey == "alice|bob" && invitation.Status == "pending"));
		}

		[Fact]
		public async Task ConcurrentExactReplay_CreatesOneChapterAndReturnsTheSameResult()
		{
				await MigrateAsync();
				await FinishSeededChapterAsync();
				var creation = CreateInvitation();

				await using (var createContext = CreateContext())
				{
						var created = await new PairInvitationStore(createContext)
								.CreatePairInvitationAsync(creation, CancellationToken.None);
						Assert.Equal(PairInvitationStoreStatus.Succeeded, created.Status);
				}

				var acceptance = AcceptInvitation(creation);
				var replayTasks = Enumerable.Range(0, 2).Select(async _ =>
				{
						await using var dbContext = CreateContext();
						return await new PairInvitationStore(dbContext)
								.AcceptPairInvitationAsync(acceptance, CancellationToken.None);
				});
				var results = await Task.WhenAll(replayTasks);

				Assert.All(results, result => Assert.Equal(PairInvitationStoreStatus.Succeeded, result.Status));
				Assert.NotNull(results[0].CreatedChapterId);
				Assert.Equal(results[0].CreatedChapterId, results[1].CreatedChapterId);
				Assert.Equal(results[0].ResolvedAtUtc, results[1].ResolvedAtUtc);

				await using var verify = CreateContext();
				Assert.Equal(1, await verify.Worlds.CountAsync(world =>
						world.ScenarioDefinitionId == "first-home" &&
						world.ScenarioDefinitionVersion == 1 &&
						world.WorldId != SeedWorldId));

				await using var conflictContext = CreateContext();
				var changedReplay = await new PairInvitationStore(conflictContext)
						.AcceptPairInvitationAsync(acceptance with { Locale = "ru" }, CancellationToken.None);
				Assert.Equal(PairInvitationStoreStatus.Conflict, changedReplay.Status);
				var conflict = await new PairInvitationStore(conflictContext)
						.CreatePairInvitationAsync(CreateInvitation() with { InvitationId = Guid.NewGuid() }, CancellationToken.None);
				Assert.Equal(PairInvitationStoreStatus.Conflict, conflict.Status);
		}

		[Fact]
		public async Task Accept_RejectsAnActivePairChapterAndDoesNotExposeTokenValidityToAnotherActor()
		{
				await MigrateAsync();
				await FinishSeededChapterAsync();
				var creation = CreateInvitation();

				await using (var createContext = CreateContext())
				{
						var created = await new PairInvitationStore(createContext)
								.CreatePairInvitationAsync(creation, CancellationToken.None);
						Assert.Equal(PairInvitationStoreStatus.Succeeded, created.Status);
				}

				await using (var dbContext = CreateContext())
				{
						var wrongActor = await new PairInvitationStore(dbContext).AcceptPairInvitationAsync(
								AcceptInvitation(creation) with { ActorUserName = "alice" },
								CancellationToken.None);
						Assert.Equal(PairInvitationStoreStatus.NotFound, wrongActor.Status);
				}

				await ReactivateSeededChapterAsync();
				await using var acceptContext = CreateContext();
				var accepted = await new PairInvitationStore(acceptContext)
						.AcceptPairInvitationAsync(AcceptInvitation(creation), CancellationToken.None);
				Assert.Equal(PairInvitationStoreStatus.Conflict, accepted.Status);
		}

		[Fact]
		public async Task SnapshotHashMigrationAndRestore_RejectTampering()
		{
				await MigrateAsync();

				await using (var validContext = CreateContext())
				{
						var seed = await validContext.Worlds.AsNoTracking()
								.SingleAsync(world => world.WorldId == SeedWorldId);
						Assert.Equal(ExpectedSnapshotHash, seed.ScenarioSnapshotHash);
						Assert.NotNull(await new WorldStateStore(validContext).LoadAsync(SeedWorldId, CancellationToken.None));
				}

				await using (var tamperContext = CreateContext())
				{
						var seed = await tamperContext.Worlds.SingleAsync(world => world.WorldId == SeedWorldId);
						seed.ScenarioSnapshotHash = new string('0', 64);
						await tamperContext.SaveChangesAsync();
						await Assert.ThrowsAsync<InvalidDataException>(() =>
								new WorldStateStore(tamperContext).LoadAsync(SeedWorldId, CancellationToken.None));

						seed.ScenarioSnapshotHash = ExpectedSnapshotHash;
						seed.ScenarioSnapshotJson = seed.ScenarioSnapshotJson!.Replace(
								"\"startingBalance\":1000",
								"\"startingBalance\":1001",
								StringComparison.Ordinal);
						await tamperContext.SaveChangesAsync();
						await Assert.ThrowsAsync<InvalidDataException>(() =>
								new WorldStateStore(tamperContext).LoadAsync(SeedWorldId, CancellationToken.None));
				}
		}

		private static PairInvitationCreation CreateInvitation()
		{
				var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
				return new PairInvitationCreation(
						Guid.NewGuid(),
						"Alice",
						"Bob",
						"alice|bob",
						HashToken(new string('a', 64)),
						"first-home",
						1,
						"consent-v1",
						InviterAdultConfirmed: true,
						InviterPrivacyAcknowledged: true,
						InviterPrivacyVersion: "privacy-v1",
						InviterLocale: "ru",
						now,
						now.AddMinutes(15));
		}

		private static PairInvitationAcceptance AcceptInvitation(PairInvitationCreation creation) => new(
				creation.InvitationId,
				creation.TokenHash,
				"bob",
				AdultConfirmed: true,
				PrivacyAcknowledged: true,
				"privacy-v1",
				"en",
				"consent-v1",
				creation.CreatedAtUtc.AddMinutes(1));

		private static string HashToken(string token) =>
				Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

		private async Task FinishSeededChapterAsync()
		{
				await using var dbContext = CreateContext();
				var seed = await dbContext.Worlds.SingleAsync(world => world.WorldId == SeedWorldId);
				seed.Lifecycle = "ended";
				seed.EndedAtUtc = new DateTimeOffset(2026, 1, 2, 0, 0, 1, TimeSpan.Zero);
				seed.EndedByParticipantId = "participant-alice";
				var participants = await dbContext.WorldParticipants
						.Where(participant => participant.WorldId == SeedWorldId)
						.ToListAsync();
				foreach (var participant in participants)
				{
						participant.MembershipStatus = "exited";
						participant.ExitedAtUtc = seed.EndedAtUtc;
				}

				await dbContext.SaveChangesAsync();
		}

		private async Task ReactivateSeededChapterAsync()
		{
				await using var dbContext = CreateContext();
				var seed = await dbContext.Worlds.SingleAsync(world => world.WorldId == SeedWorldId);
				seed.Lifecycle = "arrival";
				seed.EndedAtUtc = null;
				seed.EndedByParticipantId = null;
				var participants = await dbContext.WorldParticipants
						.Where(participant => participant.WorldId == SeedWorldId)
						.ToListAsync();
				foreach (var participant in participants)
				{
						participant.MembershipStatus = "active";
						participant.ExitedAtUtc = null;
				}

				await dbContext.SaveChangesAsync();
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
