using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class WorldReadModelAuthorizationTests : IAsyncLifetime
{
		private const string ChapterId = "first-home-alice-bob";
		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

				[Fact]
		public async Task LegacyAndLiveReadSurfacesExcludeChaptersAndRequireCurrentPolicy()
		{
				await MigrateAsync();
				await using var dbContext = CreateContext();
				var readModel = new WorldReadModel(dbContext);

				var participantWorlds = await readModel.ListWorldsAsync("alice", false, CancellationToken.None);
				var adminWorlds = await readModel.ListAdminWorldsAsync(CancellationToken.None);
				var adminParticipantView = await readModel.ListWorldsAsync("admin", true, CancellationToken.None);

				// Active members see their chapter in the worlds list (the UI chapter entry point);
				// legacy read surfaces and the admin spectator list still exclude chapters.
				var listedChapter = Assert.Single(participantWorlds, world => world.WorldId == ChapterId);
				Assert.Equal("first-home", listedChapter.ScenarioId);
				Assert.DoesNotContain(adminWorlds, world => world.WorldId == ChapterId);
				Assert.DoesNotContain(adminParticipantView, world => world.WorldId == ChapterId);
				Assert.False(await readModel.IsLegacyWorldAsync(ChapterId, CancellationToken.None));
				Assert.Empty(await readModel.ListPurchasesAsync(ChapterId, CancellationToken.None));
				Assert.Contains(ChapterId, await readModel.ListLiveWorldIdsAsync("alice", CancellationToken.None));
				Assert.NotNull(await readModel.GetChapterAsync(ChapterId, "alice", CancellationToken.None));

				var alice = await dbContext.WorldParticipants.SingleAsync(participant =>
				participant.WorldId == ChapterId && participant.UserName == "alice");
				alice.ActiveConsentVersion = "consent-stale";
				await dbContext.SaveChangesAsync();
				dbContext.ChangeTracker.Clear();

				var staleConsent = Assert.IsType<ChapterMembershipSnapshot>(
				await readModel.GetChapterMembershipAsync(ChapterId, "alice", CancellationToken.None));
				Assert.False(staleConsent.IsActive);
				Assert.Null(await readModel.GetChapterAsync(ChapterId, "alice", CancellationToken.None));
				Assert.DoesNotContain(ChapterId, await readModel.ListLiveWorldIdsAsync("alice", CancellationToken.None));

				// Authorization parity: stale consent must hide the chapter from the worlds list too.
				Assert.DoesNotContain(ChapterId, (await readModel.ListWorldsAsync("alice", false, CancellationToken.None)).Select(world => world.WorldId));

				alice = await dbContext.WorldParticipants.SingleAsync(participant =>
				participant.WorldId == ChapterId && participant.UserName == "alice");
				alice.ActiveConsentVersion = PairInvitationService.ActiveConsentVersion;
				alice.PrivacyVersion = "privacy-stale";
				await dbContext.SaveChangesAsync();
				dbContext.ChangeTracker.Clear();

				var stalePrivacy = Assert.IsType<ChapterMembershipSnapshot>(
				await readModel.GetChapterMembershipAsync(ChapterId, "alice", CancellationToken.None));
				Assert.False(stalePrivacy.IsActive);
				Assert.Null(await readModel.GetChapterAsync(ChapterId, "alice", CancellationToken.None));
				Assert.DoesNotContain(ChapterId, await readModel.ListLiveWorldIdsAsync("alice", CancellationToken.None));

				// Authorization parity: stale privacy policy must hide the chapter from the worlds list too.
				Assert.DoesNotContain(ChapterId, (await readModel.ListWorldsAsync("alice", false, CancellationToken.None)).Select(world => world.WorldId));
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
