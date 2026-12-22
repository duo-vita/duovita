using System.Net;
using System.Net.Http.Json;
using DuoVita.Contracts;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

public sealed class PairInvitationApiTests : IClassFixture<ApiFixture>
{
		private readonly ApiFixture _fixture;

		public PairInvitationApiTests(ApiFixture fixture)
		{
				_fixture = fixture;
		}

		[Fact]
		public async Task Invitation_IsInviteeOnlyOneTimeAndPrivate()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				PairInvitationTestFixtures.AssertValid(users);
				using var inviter = await LoginAsync(users.Inviter);
				using var invitee = await LoginAsync(users.Invitee);
				using var outsider = await LoginAsync(users.Outsider);

				using var create = await inviter.PostAsJsonAsync("/api/pair-invitations", CreateRequest(users.Invitee));
				Assert.Equal(HttpStatusCode.Created, create.StatusCode);
				var invitation = await create.Content.ReadFromJsonAsync<PairInvitationCreateView>();
				Assert.NotNull(invitation);
				Assert.Equal("pending", invitation.Status);
				Assert.Matches("^[0-9a-f]{64}$", invitation.Token);

				using var wrongActor = await outsider.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						AcceptRequest(invitation.Token));
				Assert.Equal(HttpStatusCode.NotFound, wrongActor.StatusCode);

				using var accepted = await invitee.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						AcceptRequest(invitation.Token));
				Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
				var result = await accepted.Content.ReadFromJsonAsync<PairInvitationAcceptView>();
				Assert.NotNull(result);
				Assert.Equal("accepted", result.Status);

				using var replay = await invitee.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						AcceptRequest(invitation.Token));
				Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
				var replayed = await replay.Content.ReadFromJsonAsync<PairInvitationAcceptView>();
				Assert.NotNull(replayed);
				Assert.Equal(result.ChapterId, replayed.ChapterId);

				using var outsiderRead = await outsider.GetAsync($"/api/chapters/{result.ChapterId}");
				Assert.Equal(HttpStatusCode.Forbidden, outsiderRead.StatusCode);
		}

		[Fact]
		public async Task Invitation_RejectsInvalidConsentAndHonorsRoleSpecificResolution()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				PairInvitationTestFixtures.AssertValid(users);
				using var inviter = await LoginAsync(users.Inviter);
				using var invitee = await LoginAsync(users.Invitee);

				using var invalid = await inviter.PostAsJsonAsync(
						"/api/pair-invitations",
						CreateRequest(users.Invitee) with { AdultConfirmed = false });
				Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

				using var create = await inviter.PostAsJsonAsync("/api/pair-invitations", CreateRequest(users.Invitee));
				Assert.Equal(HttpStatusCode.Created, create.StatusCode);
				var invitation = await create.Content.ReadFromJsonAsync<PairInvitationCreateView>();
				Assert.NotNull(invitation);

				using var wrongRevoker = await invitee.PostAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/revoke", null);
				Assert.Equal(HttpStatusCode.Forbidden, wrongRevoker.StatusCode);

				using var revoked = await inviter.PostAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/revoke", null);
				Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

				using var acceptRevoked = await invitee.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						AcceptRequest(invitation.Token));
				Assert.Equal(HttpStatusCode.NotFound, acceptRevoked.StatusCode);
		}

		private async Task<HttpClient> LoginAsync(string userName)
		{
				var client = _fixture.CreateClient();
				using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName));
				Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
				return client;
		}

		private static PairInvitationCreateRequest CreateRequest(string invitee) => new(
				invitee,
				AdultConfirmed: true,
				PrivacyAcknowledged: true,
				PrivacyVersion: "privacy-v1",
				Locale: "ru");

		private static PairInvitationAcceptRequest AcceptRequest(string token) => new(
				token,
				AdultConfirmed: true,
				PrivacyAcknowledged: true,
				PrivacyVersion: "privacy-v1",
				Locale: "en");
}
