using System.Globalization;
using DuoVita.Application;
using DuoVita.GrainInterfaces;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class WorldGrainChapterAuthorizationTests : IClassFixture<OrleansFixture>
{
		private const string ChapterId = "first-home-alice-bob";
		private readonly OrleansFixture _fixture;

		public WorldGrainChapterAuthorizationTests(OrleansFixture fixture) => _fixture = fixture;

		private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(ChapterId);

		[Fact]
		public async Task CurrentPolicyIsRequiredAndExitReplayBypassesOnlyInactiveMembershipGate()
		{
				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"ActiveConsentVersion\" = @stale WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("stale", "consent-stale"),
						("world", ChapterId),
						("user", "alice"));

				var staleConsent = await Grain.SubmitWishesAsync(
						WishesCommand("stale-consent"),
						CancellationToken.None);
				Assert.False(staleConsent.Succeeded);
				Assert.Equal(403, staleConsent.StatusCode);

				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"ActiveConsentVersion\" = @current, \"PrivacyVersion\" = @stale WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("current", PairInvitationService.ActiveConsentVersion),
						("stale", "privacy-stale"),
						("world", ChapterId),
						("user", "alice"));

				var stalePrivacy = await Grain.SubmitWishesAsync(
						WishesCommand("stale-privacy"),
						CancellationToken.None);
				Assert.False(stalePrivacy.Succeeded);
				Assert.Equal(403, stalePrivacy.StatusCode);
				Assert.Equal(1L, Convert.ToInt64(
						await _fixture.ScalarAsync(
								"SELECT \"Version\" FROM \"Worlds\" WHERE \"WorldId\" = @world",
								("world", ChapterId)),
						CultureInfo.InvariantCulture));

				await _fixture.ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"PrivacyVersion\" = @current WHERE \"WorldId\" = @world AND \"UserName\" = @user",
						("current", PairInvitationService.CurrentPrivacyVersion),
						("world", ChapterId),
						("user", "alice"));

				var priorWriteKey = "wish-before-exit-" + Guid.NewGuid().ToString("N");
				var priorWrite = await Grain.SubmitWishesAsync(
						WishesCommand(priorWriteKey),
						CancellationToken.None);
				Assert.True(priorWrite.Succeeded, priorWrite.ErrorMessage);
				Assert.Equal(2, priorWrite.Chapter!.Version);

				var exitKey = "exit-replay-" + Guid.NewGuid().ToString("N");
				var exit = new GrainInterfaces.ExitChapterCommand("alice", 2, exitKey);
				var first = await Grain.ExitChapterAsync(exit, CancellationToken.None);
				Assert.True(first.Succeeded, first.ErrorMessage);
				Assert.Equal(3, first.Chapter!.Version);

				var replay = await Grain.ExitChapterAsync(exit, CancellationToken.None);
				Assert.True(replay.Succeeded, replay.ErrorMessage);
				Assert.Equal(3, replay.Chapter!.Version);

				var priorWriteReplay = await Grain.SubmitWishesAsync(
						WishesCommand(priorWriteKey),
						CancellationToken.None);
				Assert.False(priorWriteReplay.Succeeded);
				Assert.Equal(403, priorWriteReplay.StatusCode);

				var newExit = await Grain.ExitChapterAsync(
						new GrainInterfaces.ExitChapterCommand("alice", 3, "new-exit-" + Guid.NewGuid().ToString("N")),
						CancellationToken.None);
				Assert.False(newExit.Succeeded);
				Assert.Equal(403, newExit.StatusCode);

				var newWrite = await Grain.SubmitWishesAsync(
						new GrainInterfaces.SubmitWishesCommand(
								"bob",
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal),
								1,
								2,
								"after-exit-" + Guid.NewGuid().ToString("N")),
						CancellationToken.None);
				Assert.False(newWrite.Succeeded);
				Assert.Equal(403, newWrite.StatusCode);
		}

		private static GrainInterfaces.SubmitWishesCommand WishesCommand(string key) => new(
				"alice",
				["bed"],
				false,
				new Dictionary<string, string>(StringComparer.Ordinal),
				1,
				1,
				key);
}
