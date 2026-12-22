using System.Net;
using System.Net.Http.Json;
using DuoVita.Contracts;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class ChapterApiTests : IClassFixture<ApiFixture>
{
		private readonly ApiFixture _fixture;

		public ChapterApiTests(ApiFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public async Task ChapterFlow_PreservesPrivacyAndCompletesExactlyOnce()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				PairInvitationTestFixtures.AssertValid(users);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				using var mallory = await LoginAsync(users.Outsider);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				var initial = await GetChapterAsync(alice, chapterId);
				Assert.Equal(1, initial.Version);
				Assert.Equal(1000, initial.Balance);
				Assert.Equal(6, initial.Catalog.Count);
				Assert.Empty(initial.RevealedWishes);

				var aliceWish = await SendAsync(
						alice,
						HttpMethod.Put,
						$"/api/chapters/{chapterId}/wishes",
						new SubmitChapterWishesRequest(
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal) { ["bed"] = "comfort" },
								initial.Version,
								1),
						"chapter-wish-alice-0001");
				Assert.True(
						aliceWish.StatusCode == HttpStatusCode.OK,
						$"Wish submission returned {(int)aliceWish.StatusCode}: {await aliceWish.Content.ReadAsStringAsync()}");
				Assert.Equal(2, (await aliceWish.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var waiting = await GetChapterAsync(bob, chapterId);
				Assert.True(waiting.Partner!.HasSubmittedWishes);
				Assert.Empty(waiting.RevealedWishes);
				Assert.Null(waiting.Self.Wish);

				using var outsider = await mallory.GetAsync($"/api/chapters/{chapterId}");
				Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);

				var bobWish = await SendAsync(
						bob,
						HttpMethod.Put,
						$"/api/chapters/{chapterId}/wishes",
						new SubmitChapterWishesRequest(
								[],
								true,
								null,
								2,
								1),
						"chapter-wish-bob-0001");
				Assert.Equal(HttpStatusCode.OK, bobWish.StatusCode);
				Assert.Equal(3, (await bobWish.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var revealed = await GetChapterAsync(alice, chapterId);
				Assert.Equal("decisions", revealed.Lifecycle);
				Assert.Equal(2, revealed.RevealedWishes.Count);
				Assert.Contains(revealed.RevealedWishes, wish => wish.SelectionIds.SequenceEqual(["bed"]));
				Assert.Contains(revealed.RevealedWishes, wish => wish.ReserveBudget);

				var invalidQuantity = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/proposals",
						new ProposeChapterPurchaseRequest("table-kitchen", 2, 3),
						"chapter-proposal-invalid-0001");
				Assert.Equal(HttpStatusCode.BadRequest, invalidQuantity.StatusCode);

				var proposal = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/proposals",
						new ProposeChapterPurchaseRequest("table-kitchen", 1, 3),
						"chapter-proposal-0001");
				Assert.Equal(HttpStatusCode.Created, proposal.StatusCode);
				Assert.Equal(4, (await proposal.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var pending = await GetChapterAsync(bob, chapterId);
				var pendingProposal = Assert.Single(pending.Proposals, candidate => candidate.Status == "pending");
				Assert.Equal("table-kitchen", pendingProposal.ItemId);
				Assert.Contains(ChapterActionNames.ConfirmProposal, pending.Self.ValidActions);
				Assert.DoesNotContain(ChapterActionNames.ConfirmProposal, (await GetChapterAsync(alice, chapterId)).Self.ValidActions);

				var confirm = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/proposals/{pendingProposal.ProposalId}/confirm",
						new ChapterVersionRequest(4),
						"chapter-confirm-0001");
				Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
				Assert.Equal(5, (await confirm.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				using var confirmReplay = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/proposals/{pendingProposal.ProposalId}/confirm",
						new ChapterVersionRequest(4),
						"chapter-confirm-0001");
				Assert.Equal(HttpStatusCode.OK, confirmReplay.StatusCode);
				Assert.Equal(5, (await confirmReplay.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var purchased = await GetChapterAsync(alice, chapterId);
				Assert.Equal(800, purchased.Balance);
				Assert.Single(purchased.Inventory, item => item.ItemId == "table-kitchen" && item.Quantity == 1);

				var finishRequest = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/finish/request",
						new ChapterVersionRequest(5),
						"chapter-finish-request-0001");
				Assert.Equal(HttpStatusCode.Created, finishRequest.StatusCode);
				Assert.Equal(6, (await finishRequest.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var finish = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/finish/agree",
						new ChapterVersionRequest(6),
						"chapter-finish-agree-0001");
				Assert.Equal(HttpStatusCode.OK, finish.StatusCode);
				Assert.Equal(7, (await finish.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				var completed = await GetChapterAsync(alice, chapterId);
				Assert.Equal("completed", completed.Lifecycle);
				Assert.NotNull(completed.Keepsake);
				Assert.Empty(completed.Self.ValidActions);
		}

		[Fact]
		public async Task ChapterExit_BlocksLaterReadsAndCommands()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				PairInvitationTestFixtures.AssertValid(users);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				using var exit = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/exit",
						new ChapterVersionRequest(1),
						"chapter-exit-0001");
				Assert.True(
						exit.StatusCode == HttpStatusCode.OK,
						$"Exit returned {(int)exit.StatusCode}: {await exit.Content.ReadAsStringAsync()}");
				Assert.Equal(2, (await exit.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version);

				using var aliceRead = await alice.GetAsync($"/api/chapters/{chapterId}");
				Assert.Equal(HttpStatusCode.Forbidden, aliceRead.StatusCode);
				using var bobRead = await bob.GetAsync($"/api/chapters/{chapterId}");
				Assert.Equal(HttpStatusCode.Forbidden, bobRead.StatusCode);

				using var laterWrite = await SendAsync(
						bob,
						HttpMethod.Put,
						$"/api/chapters/{chapterId}/wishes",
						new SubmitChapterWishesRequest(
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal),
								2,
								1),
						"chapter-after-exit-0001");
				Assert.Equal(HttpStatusCode.Forbidden, laterWrite.StatusCode);
		}

		private async Task<HttpClient> LoginAsync(string userName)
		{
				var client = _fixture.CreateClient();
				using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				return client;
		}

		private static async Task<string> CreateChapterAsync(HttpClient alice, HttpClient bob, string invitee)
		{
				using var create = await alice.PostAsJsonAsync(
						"/api/pair-invitations",
						new PairInvitationCreateRequest(
								invitee,
								true,
								true,
								"privacy-v1",
								"ru"));
				Assert.Equal(HttpStatusCode.Created, create.StatusCode);
				var invitation = await create.Content.ReadFromJsonAsync<PairInvitationCreateView>();
				Assert.NotNull(invitation);

				using var accept = await bob.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						new PairInvitationAcceptRequest(
								invitation.Token,
								true,
								true,
								"privacy-v1",
								"en"));
				Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
				var accepted = await accept.Content.ReadFromJsonAsync<PairInvitationAcceptView>();
				Assert.NotNull(accepted);
				return accepted.ChapterId;
		}

		private static async Task<ChapterView> GetChapterAsync(HttpClient client, string chapterId)
		{
				var chapter = await client.GetFromJsonAsync<ChapterView>($"/api/chapters/{chapterId}");
				Assert.NotNull(chapter);
				return chapter;
		}

		private static Task<HttpResponseMessage> SendAsync<T>(
				HttpClient client,
				HttpMethod method,
				string path,
				T body,
				string idempotencyKey)
		{
				var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
				request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
				return client.SendAsync(request);
		}
}
