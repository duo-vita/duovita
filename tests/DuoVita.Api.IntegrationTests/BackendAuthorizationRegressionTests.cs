using System.Net;
using System.Net.Http.Json;
using DuoVita.Api.Auth;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Npgsql;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class BackendAuthorizationRegressionTests : IClassFixture<ApiFixture>
{
		private const string LegacyWorldId = "demo-world-1";
		private const string ChapterId = "first-home-alice-bob";
		private readonly ApiFixture _fixture;

		public BackendAuthorizationRegressionTests(ApiFixture fixture) => _fixture = fixture;

		[Fact]
		public async Task ChapterIsExcludedFromLegacyReadsAndAdminCannotJoinGameplayHub()
		{
				using var alice = await LoginAsync("alice");
				using var admin = await LoginAsync("admin");

				// Alice sees the seeded chapter as a world card entry (scenarioId marks it); the admin
				// worlds list stays legacy-only. Legacy world detail/purchases still exclude chapters.
				var participantWorlds = await alice.GetFromJsonAsync<IReadOnlyList<WorldView>>("/api/worlds");
				var adminParticipantWorlds = await admin.GetFromJsonAsync<IReadOnlyList<WorldView>>("/api/worlds");
				var adminWorlds = await admin.GetFromJsonAsync<IReadOnlyList<AdminWorldView>>("/api/admin/worlds");
				var listedChapter = Assert.Single(participantWorlds!, world => world.WorldId == ChapterId);
				Assert.Equal("first-home", listedChapter.ScenarioId);
				Assert.DoesNotContain(adminParticipantWorlds!, world => world.WorldId == ChapterId);
				Assert.DoesNotContain(adminWorlds!, world => world.WorldId == ChapterId);
				using var outsider = await LoginAsync("mallory");
				var outsiderWorlds = await outsider.GetFromJsonAsync<IReadOnlyList<WorldView>>("/api/worlds");
				Assert.DoesNotContain(outsiderWorlds!, world => world.WorldId == ChapterId);

				using var chapterAsLegacy = await alice.GetAsync($"/api/worlds/{ChapterId}");
				Assert.Equal(HttpStatusCode.NotFound, chapterAsLegacy.StatusCode);
				using var chapterPurchases = await alice.GetAsync($"/api/worlds/{ChapterId}/purchases");
				Assert.Equal(HttpStatusCode.NotFound, chapterPurchases.StatusCode);

				var adminCookie = await LoginAndGetCookieAsync("admin");
				await using var connection = CreateHubConnection(adminCookie);
				await connection.StartAsync();
				await connection.InvokeAsync("JoinWorld", LegacyWorldId);
				await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinWorld", ChapterId));
		}

		[Fact]
		public async Task HubRequiresExactCurrentChapterConsentAndPrivacyVersions()
		{
				using var alice = await LoginAsync("alice");
				using var mallory = await LoginAsync("mallory");
				var chapterId = await CreateChapterAsync(alice, mallory, "mallory");
				var aliceCookie = await LoginAndGetCookieAsync("alice");
				await using var connection = CreateHubConnection(aliceCookie);
				await connection.StartAsync();

				try
				{
						await UpdateAlicePolicyAsync(chapterId, "consent-stale", "privacy-v1");
						await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinWorld", chapterId));

						await UpdateAlicePolicyAsync(chapterId, "consent-v1", "privacy-stale");
						await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("JoinWorld", chapterId));

						await UpdateAlicePolicyAsync(chapterId, "consent-v1", "privacy-v1");
						await connection.InvokeAsync("JoinWorld", chapterId);
				}
				finally
				{
						await UpdateAlicePolicyAsync(chapterId, "consent-v1", "privacy-v1");
						await EndChapterAsync(chapterId);
				}
		}

		[Fact]
		public async Task DirectChapterReadReturnsNullForEndedWorldWithActiveMembership()
		{
				using var alice = await LoginAsync("alice");
				using var mallory = await LoginAsync("mallory");
				var chapterId = await CreateChapterAsync(alice, mallory, "mallory");

				try
				{
						await SetChapterLifecycleAsync(chapterId, "ended");

						using var scope = _fixture.Services.CreateScope();
						var readModel = scope.ServiceProvider.GetRequiredService<IWorldReadModel>();
						var membership = await readModel.GetChapterMembershipAsync(
								chapterId,
								"alice",
								CancellationToken.None);
						Assert.NotNull(membership);
						Assert.True(membership.IsActive);
						Assert.Null(await readModel.GetChapterAsync(
								chapterId,
								"alice",
								CancellationToken.None));
				}
				finally
				{
						await EndChapterAsync(chapterId);
				}
		}

		[Fact]
		public async Task ExitIdempotencyReplayReachesDurableOperationAfterMembershipBecomesInactive()
		{
				using var alice = await LoginAsync("alice");
				using var mallory = await LoginAsync("mallory");
				var chapterId = await CreateChapterAsync(alice, mallory, "mallory");
				var key = "http-exit-replay-" + Guid.NewGuid().ToString("N");

				using var first = await SendAsync(
						alice,
						$"/api/chapters/{chapterId}/exit",
						new ChapterVersionRequest(1),
						key);
				Assert.Equal(HttpStatusCode.OK, first.StatusCode);
				Assert.Equal(2, (await first.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				using var replay = await SendAsync(
						alice,
						$"/api/chapters/{chapterId}/exit",
						new ChapterVersionRequest(1),
						key);
				Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
				Assert.Equal(2, (await replay.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var newWriteRequest = new HttpRequestMessage(
						HttpMethod.Put,
						$"/api/chapters/{chapterId}/wishes")
				{
						Content = JsonContent.Create(new SubmitChapterWishesRequest(
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal),
								2,
								1)),
				};
				newWriteRequest.Headers.TryAddWithoutValidation(
						"Idempotency-Key",
						"after-http-exit-" + Guid.NewGuid().ToString("N"));
				using var newWrite = await mallory.SendAsync(newWriteRequest);
				Assert.Equal(HttpStatusCode.Forbidden, newWrite.StatusCode);
		}

		[Fact]
		public async Task ExistingAdminCookieIsRejectedAfterAdminAuthIsDisabled()
		{
				var keyDirectory = Path.Combine(Path.GetTempPath(), "duovita-admin-revoke-" + Guid.NewGuid().ToString("N"));
				try
				{
						using var enabled = _fixture.CreateIsolatedFactory(builder =>
						{
								builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
								builder.UseSetting("Auth:AllowSyntheticAuth", "true");
								builder.UseSetting("Auth:AllowSyntheticAdminAuth", "true");
								builder.UseSetting("Orleans:SiloPort", "12311");
								builder.UseSetting("Orleans:GatewayPort", "31311");
								builder.UseSetting("Orleans:ClusterId", "duovita-admin-cookie-a");
								builder.UseSetting("Orleans:ServiceId", "duovita-admin-cookie-a");
						});
						using var disabled = _fixture.CreateIsolatedFactory(builder =>
						{
								builder.UseSetting("DataProtection:KeyDirectory", keyDirectory);
								builder.UseSetting("Auth:AllowSyntheticAuth", "true");
								builder.UseSetting("Auth:AllowSyntheticAdminAuth", "false");
								builder.UseSetting("Orleans:SiloPort", "12312");
								builder.UseSetting("Orleans:GatewayPort", "31312");
								builder.UseSetting("Orleans:ClusterId", "duovita-admin-cookie-b");
								builder.UseSetting("Orleans:ServiceId", "duovita-admin-cookie-b");
						});

						using var issuer = CreateCookielessClient(enabled);
						using var issued = await issuer.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin"));
						Assert.Equal(HttpStatusCode.NoContent, issued.StatusCode);
						var cookie = issued.Headers.GetValues(HeaderNames.SetCookie).Single().Split(';')[0];

						using var validator = CreateCookielessClient(disabled);
						validator.DefaultRequestHeaders.Add(HeaderNames.Cookie, cookie);
						using var session = await validator.GetAsync("/api/auth/me");
						Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);
				}
				finally
				{
						if (Directory.Exists(keyDirectory))
						{
								Directory.Delete(keyDirectory, recursive: true);
						}
				}
		}

		private async Task<HttpClient> LoginAsync(string userName)
		{
				var client = _fixture.CreateClient();
				using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				return client;
		}

		private async Task<string> LoginAndGetCookieAsync(string userName)
		{
				using var client = _fixture.CreateCookielessClient();
				using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				return response.Headers.GetValues(HeaderNames.SetCookie).Single().Split(';')[0];
		}

		private HubConnection CreateHubConnection(string cookie)
		{
				return new HubConnectionBuilder()
						.WithUrl(
								new Uri(_fixture.BaseAddress, "hubs/worlds"),
								options =>
								{
										options.HttpMessageHandlerFactory = _ => _fixture.CreateHandler();
										options.Headers.Add(HeaderNames.Cookie, cookie);
										options.Transports = HttpTransportType.LongPolling;
								})
						.Build();
		}

		private async Task UpdateAlicePolicyAsync(string chapterId, string consentVersion, string privacyVersion)
		{
				await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
				await connection.OpenAsync();
				await using var command = connection.CreateCommand();
				command.CommandText = "UPDATE \"WorldParticipants\" SET \"ActiveConsentVersion\" = @consent, \"PrivacyVersion\" = @privacy WHERE \"WorldId\" = @world AND \"UserName\" = 'alice'";
				command.Parameters.AddWithValue("consent", consentVersion);
				command.Parameters.AddWithValue("privacy", privacyVersion);
				command.Parameters.AddWithValue("world", chapterId);
				await command.ExecuteNonQueryAsync();
		}

		private async Task SetChapterLifecycleAsync(string chapterId, string lifecycle)
		{
				await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
				await connection.OpenAsync();
				await using var command = connection.CreateCommand();
				command.CommandText = "UPDATE \"Worlds\" SET \"Lifecycle\" = @lifecycle WHERE \"WorldId\" = @world";
				command.Parameters.AddWithValue("lifecycle", lifecycle);
				command.Parameters.AddWithValue("world", chapterId);
				await command.ExecuteNonQueryAsync();
		}

		private async Task EndChapterAsync(string chapterId)
		{
				await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
				await connection.OpenAsync();
				await using var command = connection.CreateCommand();
				command.CommandText = "UPDATE \"WorldParticipants\" SET \"MembershipStatus\" = 'exited', \"ExitedAtUtc\" = CURRENT_TIMESTAMP WHERE \"WorldId\" = @world; UPDATE \"Worlds\" SET \"Lifecycle\" = 'ended', \"EndedAtUtc\" = CURRENT_TIMESTAMP WHERE \"WorldId\" = @world";
				command.Parameters.AddWithValue("world", chapterId);
				await command.ExecuteNonQueryAsync();
		}

		private static async Task<string> CreateChapterAsync(HttpClient inviter, HttpClient invitee, string inviteeUserName)
		{
				using var create = await inviter.PostAsJsonAsync(
						"/api/pair-invitations",
						new PairInvitationCreateRequest(inviteeUserName, true, true, "privacy-v1", "ru"));
				Assert.Equal(HttpStatusCode.Created, create.StatusCode);
				var invitation = await create.Content.ReadFromJsonAsync<PairInvitationCreateView>();
				using var accept = await invitee.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation!.InvitationId}/accept",
						new PairInvitationAcceptRequest(invitation.Token, true, true, "privacy-v1", "en"));
				Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
				return (await accept.Content.ReadFromJsonAsync<PairInvitationAcceptView>())!.ChapterId;
		}

		private static Task<HttpResponseMessage> SendAsync<T>(
				HttpClient client,
				string path,
				T body,
				string idempotencyKey)
		{
				var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
				request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
				return client.SendAsync(request);
		}

		private static HttpClient CreateCookielessClient(WebApplicationFactory<Program> factory) =>
				factory.CreateClient(new WebApplicationFactoryClientOptions
				{
						AllowAutoRedirect = false,
						HandleCookies = false,
				});
}
