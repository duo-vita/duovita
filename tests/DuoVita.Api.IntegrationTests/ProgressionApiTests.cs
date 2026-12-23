using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DuoVita.Contracts;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

/// <summary>#53 T009 API surface: strict membership predicate and reminder settings validation.</summary>
public sealed class ProgressionApiTests : IClassFixture<ApiFixture>
{
		private readonly ApiFixture _fixture;

		public ProgressionApiTests(ApiFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public async Task Progress_RequiresASession()
		{
				using var client = _fixture.CreateCookielessClient();
				var response = await client.GetAsync("/api/progress");
				Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		}

		[Fact]
		public async Task Progress_ForAnOutsiderReturns404()
		{
				using var client = _fixture.CreateClient();
				await LoginAsync(client, "mallory");
				var response = await client.GetAsync("/api/progress");
				Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		}

		[Fact]
		public async Task ReminderSettings_DefaultToOptInOff()
		{
				using var client = _fixture.CreateClient();
				await LoginAsync(client, "alice");

				var settings = await client.GetFromJsonAsync<ReminderSettingsView>("/api/reminders/settings");
				Assert.NotNull(settings);
				Assert.False(settings!.OptIn);
				Assert.Null(settings.IanaTimeZone);
				Assert.Null(settings.QuietStart);
				Assert.Null(settings.QuietEnd);
		}

		[Fact]
		public async Task ReminderSettings_PutRoundTripPersistsOptInZoneAndQuietHours()
		{
				using var client = _fixture.CreateClient();
				await LoginAsync(client, "alice");

				var save = await client.PutAsJsonAsync("/api/reminders/settings", new SaveReminderSettingsRequest(
						OptIn: true,
						IanaTimeZone: "Europe/Berlin",
						QuietStart: "22:00",
						QuietEnd: "07:00"));
				Assert.Equal(HttpStatusCode.OK, save.StatusCode);

				var saved = await save.Content.ReadFromJsonAsync<ReminderSettingsView>();
				Assert.NotNull(saved);
				Assert.True(saved!.OptIn);
				Assert.Equal("Europe/Berlin", saved.IanaTimeZone);
				Assert.Equal("22:00", saved.QuietStart);
				Assert.Equal("07:00", saved.QuietEnd);

				var fetched = await client.GetFromJsonAsync<ReminderSettingsView>("/api/reminders/settings");
				Assert.NotNull(fetched);
				Assert.Equal(saved, fetched);

				// Opting out again works and stops future deliveries.
				var optOut = await client.PutAsJsonAsync("/api/reminders/settings", new SaveReminderSettingsRequest(
						OptIn: false,
						IanaTimeZone: null,
						QuietStart: null,
						QuietEnd: null));
				Assert.Equal(HttpStatusCode.OK, optOut.StatusCode);
				var after = await optOut.Content.ReadFromJsonAsync<ReminderSettingsView>();
				Assert.False(after!.OptIn);
		}

		[Fact]
		public async Task ReminderSettings_PutRejectsInvalidTimeZonesAndQuietHours()
		{
				using var client = _fixture.CreateClient();
				await LoginAsync(client, "alice");

				var invalidZone = await client.PutAsJsonAsync("/api/reminders/settings", new SaveReminderSettingsRequest(
						OptIn: true,
						IanaTimeZone: "Mars/Olympus",
						QuietStart: null,
						QuietEnd: null));
				Assert.Equal(HttpStatusCode.BadRequest, invalidZone.StatusCode);

				var optInWithoutZone = await client.PutAsJsonAsync("/api/reminders/settings", new SaveReminderSettingsRequest(
						OptIn: true,
						IanaTimeZone: null,
						QuietStart: null,
						QuietEnd: null));
				Assert.Equal(HttpStatusCode.BadRequest, optInWithoutZone.StatusCode);

				var malformedQuiet = await client.PutAsJsonAsync("/api/reminders/settings", new SaveReminderSettingsRequest(
						OptIn: true,
						IanaTimeZone: "Europe/Berlin",
						QuietStart: "25:99",
						QuietEnd: "07:00"));
				Assert.Equal(HttpStatusCode.BadRequest, malformedQuiet.StatusCode);
		}

		[Fact]
		public async Task Reminders_ListStartsEmptyForASessionWithoutDeliveries()
		{
				using var client = _fixture.CreateClient();
				await LoginAsync(client, "bob");

				var response = await client.GetAsync("/api/reminders");
				Assert.Equal(HttpStatusCode.OK, response.StatusCode);
				var items = await response.Content.ReadFromJsonAsync<List<ReminderItemView>>();
				Assert.NotNull(items);
				Assert.Empty(items!);
		}

		[Fact]
		public async Task Progress_ReturnsTheNeutralSequenceCompleteStateAfterACompletedFirstHomeChapter()
		{
				// Seed a completed first-home chapter for a dedicated pair directly (the scanner is
				// disabled in tests; the read model derives state from the committed transition).
				var pairSuffix = Guid.NewGuid().ToString("N")[..8];
				var aliceUser = $"prog-alice-{pairSuffix}";
				var bobUser = $"prog-bob-{pairSuffix}";
				var chapterId = $"prog-chapter-{pairSuffix}";
				await SeedCompletedChapterAsync(chapterId, aliceUser, bobUser);

				using var client = _fixture.CreateClient();
				await LoginAsync(client, aliceUser);
				var response = await client.GetAsync("/api/progress");
				Assert.Equal(HttpStatusCode.OK, response.StatusCode);
				var progress = await response.Content.ReadFromJsonAsync<ProgressView>();
				Assert.NotNull(progress);
				Assert.Equal(chapterId, progress!.CurrentChapterId);
				Assert.Equal("sequenceComplete", progress.State);
				Assert.Equal("progression.sequenceComplete", progress.MessageKey);
				Assert.Null(progress.NextScenarioDefinitionId);
		}

		[Fact]
		public async Task Progress_ReturnsNotFoundForAStaleConsentMember()
		{
				// The pair exists and holds a committed transition, but the caller's consent went stale
				// (consent-v0): the strict chapter-read predicate gives them no pair context, so the read
				// stays neutral (404) instead of revealing the pair's progression state.
				var pairSuffix = Guid.NewGuid().ToString("N")[..8];
				var staleUser = $"prog-stale-{pairSuffix}";
				var partnerUser = $"prog-fresh-{pairSuffix}";
				var chapterId = $"prog-stale-chapter-{pairSuffix}";
				await SeedCompletedChapterAsync(chapterId, partnerUser, staleUser, bobConsentVersion: "consent-v0");

				using var client = _fixture.CreateClient();
				await LoginAsync(client, staleUser);
				var response = await client.GetAsync("/api/progress");
				Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		}

		private static async Task LoginAsync(HttpClient client, string userName)
		{
				var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		}

		private async Task SeedCompletedChapterAsync(
				string chapterId,
				string aliceUser,
				string bobUser,
				string? bobConsentVersion = null)
		{
				var configuration = _fixture.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
				var connectionString = configuration.GetConnectionString("DuoVita")
								?? throw new InvalidOperationException("Connection string missing.");
				await using var dbContext = new DuoVitaDbContext(
								new DbContextOptionsBuilder<DuoVitaDbContext>()
												.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
												.Options);
				dbContext.Worlds.Add(new WorldEntity
				{
						WorldId = chapterId,
						Version = 1,
						Lifecycle = "completed",
						Currency = "DV",
						CreatedAtUtc = DateTimeOffset.UtcNow,
						CompletedAtUtc = DateTimeOffset.UtcNow,
						ScenarioDefinitionId = "first-home",
						ScenarioDefinitionVersion = 1,
						Participants =
						[
								new WorldParticipantEntity
								{
												WorldId = chapterId,
												UserName = aliceUser,
												ParticipantId = $"participant-{aliceUser}",
												Order = 1,
												DisplayNameRu = "Алиса",
												DisplayNameEn = "Alice",
												MembershipStatus = "active",
												ActiveConsentVersion = DuoVita.Application.PairInvitationService.ActiveConsentVersion,
												PrivacyVersion = DuoVita.Application.PairInvitationService.CurrentPrivacyVersion,
												AdultConfirmed = true,
												PrivacyAcknowledged = true,
												JoinedAtUtc = DateTimeOffset.UtcNow,
								},
								new WorldParticipantEntity
								{
												WorldId = chapterId,
												UserName = bobUser,
												ParticipantId = $"participant-{bobUser}",
												Order = 2,
												DisplayNameRu = "Боб",
												DisplayNameEn = "Bob",
												MembershipStatus = "active",
												ActiveConsentVersion = bobConsentVersion ?? DuoVita.Application.PairInvitationService.ActiveConsentVersion,
												PrivacyVersion = DuoVita.Application.PairInvitationService.CurrentPrivacyVersion,
												AdultConfirmed = true,
												PrivacyAcknowledged = true,
												JoinedAtUtc = DateTimeOffset.UtcNow,
								},
						],
				});
				await dbContext.SaveChangesAsync();

				// Synthetic login resolves through the user directory: register the custom pair there too.
				dbContext.SyntheticUsers.Add(new SyntheticUserEntity
				{
						UserName = aliceUser,
						DisplayNameRu = "Алиса",
						DisplayNameEn = "Alice",
						Roles = "participant",
						WorldId = chapterId,
				});
				dbContext.SyntheticUsers.Add(new SyntheticUserEntity
				{
						UserName = bobUser,
						DisplayNameRu = "Боб",
						DisplayNameEn = "Bob",
						Roles = "participant",
						WorldId = chapterId,
				});
				await dbContext.SaveChangesAsync();

				// Synthetic login resolves through a cached user directory: invalidate after seeding.
				using (var scope = _fixture.Services.CreateScope())
				{
								DuoVita.Infrastructure.Identity.SyntheticUserDirectory.InvalidateCache(
												scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>());
				}

				// The transition commit is the authoritative state the progress read derives from.
				await using var commitContext = new DuoVitaDbContext(
						new DbContextOptionsBuilder<DuoVitaDbContext>()
								.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
								.Options);
				var store = new DuoVita.Infrastructure.Persistence.ProgressionStore(commitContext);
				var sequence = await store.LoadLatestSequenceAsync(CancellationToken.None);
				Assert.NotNull(sequence);
				var plan = DuoVita.Application.ChapterTransitionEngine.PlanNextTransition(
						sequence!,
						DuoVita.Application.ChapterTransitionEngine.BuildPairKey(aliceUser, bobUser),
						chapterId,
						"first-home")!;
				var result = await store.CommitTransitionAsync(
						new DuoVita.Application.TransitionCommit(plan, DateTimeOffset.UtcNow),
						CancellationToken.None);
				Assert.Equal(DuoVita.Application.TransitionCommitStatus.Committed, result.Status);
		}
}
