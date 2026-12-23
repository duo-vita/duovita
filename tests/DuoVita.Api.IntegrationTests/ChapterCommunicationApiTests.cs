using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

/// <summary>
/// Feature #52 API surface (T005): message transport, reports, admin moderation with audit trail,
/// and non-admin 403 parity across the whole admin moderation surface.
/// </summary>
public sealed class ChapterCommunicationApiTests : IClassFixture<ApiFixture>
{
		private readonly ApiFixture _fixture;

		public ChapterCommunicationApiTests(ApiFixture fixture) => _fixture = fixture;

		[Fact]
		public async Task Messages_Reports_AndAdminModeration_WorkEndToEnd()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				using var outsider = await LoginAsync(users.Outsider);
				using var admin = await LoginAsync("admin");
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				// Two consenting participants exchange ordered messages; history reconstructs from the server.
				for (var attempt = 1; attempt <= 5; attempt++)
				{
						using var sent = await SendAsync(
								attempt % 2 == 1 ? alice : bob,
								HttpMethod.Post,
								$"/api/chapters/{chapterId}/messages",
								new SendChapterMessageRequest($"Сообщение {attempt}"),
								$"chapter-message-{attempt:D2}-{Guid.NewGuid():N}");
						Assert.True(sent.StatusCode == HttpStatusCode.Created,
								$"Send {attempt} returned {(int)sent.StatusCode}: {await sent.Content.ReadAsStringAsync()}");
						var message = await sent.Content.ReadFromJsonAsync<ChapterMessageView>();
						Assert.Equal(attempt, message!.Seq);
						Assert.Equal(attempt % 2 == 1 ? users.Inviter : users.Invitee, message.SenderUserName);
				}

				using var history = await bob.GetAsync($"/api/chapters/{chapterId}/messages");
				Assert.Equal(HttpStatusCode.OK, history.StatusCode);
				var page = await history.Content.ReadFromJsonAsync<ChapterMessagesView>();
				Assert.Equal(5, page!.LatestSeq);
				Assert.Equal([1L, 2L, 3L, 4L, 5L], page.Messages.Select(message => message.Seq).ToArray());

				// Reload/reconnect: the same history reconstructs from the server for the other participant.
				using var reloaded = await alice.GetAsync($"/api/chapters/{chapterId}/messages?afterSeq=2&take=10");
				var newer = await reloaded.Content.ReadFromJsonAsync<ChapterMessagesView>();
				Assert.Equal([3L, 4L, 5L], newer!.Messages.Select(message => message.Seq).ToArray());

				// Outsider read/write 403 parity.
				using var outsiderRead = await outsider.GetAsync($"/api/chapters/{chapterId}/messages");
				Assert.Equal(HttpStatusCode.Forbidden, outsiderRead.StatusCode);
				using var outsiderSend = await SendAsync(
						outsider,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest("привет"),
						$"chapter-message-out-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Forbidden, outsiderSend.StatusCode);

				// Disallowed content is rejected with a validation problem and nothing is persisted.
				using var filtered = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest("Send me your phone number"),
						$"chapter-message-filter-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.BadRequest, filtered.StatusCode);
				Assert.Equal("application/problem+json", filtered.Content.Headers.ContentType?.MediaType);
				using (var document = JsonDocument.Parse(await filtered.Content.ReadAsStringAsync()))
				{
						Assert.Contains(
								ChapterCommunicationOptions.DoxxingPatternId,
								document.RootElement.GetProperty("detail").GetString(),
								StringComparison.Ordinal);
				}

				using var afterFilter = await alice.GetAsync($"/api/chapters/{chapterId}/messages");
				Assert.Equal(5, (await afterFilter.Content.ReadFromJsonAsync<ChapterMessagesView>())!.LatestSeq);

				// Report submission: approved reason enum + message references, acknowledged, non-punishing.
				var bobMessages = page.Messages.Where(message => message.SenderUserName == users.Invitee)
						.Select(message => message.MessageId)
						.ToList();
				using var report = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/reports",
						new FileChapterReportRequest(ChapterReportReasons.Harassment, bobMessages),
						$"chapter-report-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, report.StatusCode);
				var ack = await report.Content.ReadFromJsonAsync<ChapterReportAckView>();
				Assert.Equal("submitted", ack!.Status);

				// Unknown reason codes are rejected with a validation problem.
				using var badReason = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/reports",
						new FileChapterReportRequest("не-причина", null),
						$"chapter-report-bad-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.BadRequest, badReason.StatusCode);

				// The reported party keeps full access: reports never auto-restrict (FR-108).
				using var reportedStillActive = await bob.GetAsync($"/api/chapters/{chapterId}/messages");
				Assert.Equal(HttpStatusCode.OK, reportedStillActive.StatusCode);

				// Non-admin 403 parity across every moderation endpoint.
				foreach (var path in new[]
								 {
										 "/api/admin/reports",
										 $"/api/admin/reports/{ack.ReportId}/evidence",
								 })
				{
						using var forbidden = await outsider.GetAsync(path);
						Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
				}

				using var outsiderResolve = await SendAsync(
						outsider,
						HttpMethod.Post,
						$"/api/admin/reports/{ack.ReportId}/resolve",
						new ResolveChapterReportRequest("not an admin"),
						$"resolve-out-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Forbidden, outsiderResolve.StatusCode);

				// Admin list, audited evidence, resolve.
				using var list = await admin.GetAsync("/api/admin/reports?status=submitted");
				Assert.Equal(HttpStatusCode.OK, list.StatusCode);
				var reports = await list.Content.ReadFromJsonAsync<List<AdminChapterReportView>>();
				var listed = reports!.Single(report => report.ReportId == ack.ReportId);
				Assert.Equal(users.Inviter, listed.ReporterUserName);
				Assert.Equal(chapterId, listed.ChapterId);
				Assert.Equal(bobMessages, listed.MessageIds);
				Assert.True(listed.ContentRetained);

				int auditCountBefore;
				using (var scope = _fixture.Services.CreateScope())
				{
						var auditStore = scope.ServiceProvider.GetRequiredService<IOperatorAuditStore>();
						auditCountBefore = (await auditStore.ListAsync(ack.ReportId.ToString(), 100, CancellationToken.None)).Count;
				}

				using var evidence = await admin.GetAsync($"/api/admin/reports/{ack.ReportId}/evidence");
				Assert.Equal(HttpStatusCode.OK, evidence.StatusCode);
				var evidenceView = await evidence.Content.ReadFromJsonAsync<AdminReportEvidenceView>();
				Assert.False(evidenceView!.ContentRemoved);
				Assert.Equal(bobMessages, evidenceView.ReferencedMessageIds);
				Assert.All(evidenceView.Messages, message => Assert.NotEmpty(message.Body));

				using (var scope = _fixture.Services.CreateScope())
				{
						var auditStore = scope.ServiceProvider.GetRequiredService<IOperatorAuditStore>();
						var entries = await auditStore.ListAsync(ack.ReportId.ToString(), 100, CancellationToken.None);
						Assert.Equal(auditCountBefore + 1, entries.Count);
						Assert.Equal(AdminModerationService.EvidenceViewedAction, entries[0].Action);
						Assert.Equal("admin", entries[0].ActorUserName);
				}

				using var resolve = await SendAsync(
						admin,
						HttpMethod.Post,
						$"/api/admin/reports/{ack.ReportId}/resolve",
						new ResolveChapterReportRequest("Reviewed: neutral warning issued."),
						$"resolve-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, resolve.StatusCode);
				var resolved = await resolve.Content.ReadFromJsonAsync<AdminChapterReportView>();
				Assert.Equal("resolved", resolved!.Status);
				Assert.Equal("Reviewed: neutral warning issued.", resolved.DecisionNote);
				Assert.NotNull(resolved.ResolvedAtUtc);

				// Resolution is audited too, and an unknown report id resolves to 404.
				using (var scope = _fixture.Services.CreateScope())
				{
						var auditStore = scope.ServiceProvider.GetRequiredService<IOperatorAuditStore>();
						var entries = await auditStore.ListAsync(ack.ReportId.ToString(), 100, CancellationToken.None);
						Assert.Contains(entries, entry => entry.Action == AdminModerationService.ResolvedAction);
				}

				using var unknownResolve = await SendAsync(
						admin,
						HttpMethod.Post,
						$"/api/admin/reports/{Guid.NewGuid()}/resolve",
						new ResolveChapterReportRequest("Unknown report"),
						$"resolve-unknown-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.NotFound, unknownResolve.StatusCode);
		}

		[Fact]
		public async Task Reports_AreRateLimitedPerParticipant()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				string? throttledReportId = null;
				for (var attempt = 1; attempt <= 6; attempt++)
				{
						using var report = await SendAsync(
								alice,
								HttpMethod.Post,
								$"/api/chapters/{chapterId}/reports",
								new FileChapterReportRequest(ChapterReportReasons.Other, null),
								$"chapter-report-rl-{attempt:D2}-{Guid.NewGuid():N}");
						if (attempt <= 5)
						{
								Assert.Equal(HttpStatusCode.Created, report.StatusCode);
								throttledReportId = (await report.Content.ReadFromJsonAsync<ChapterReportAckView>())!.ReportId.ToString();
						}
						else
						{
								Assert.Equal(HttpStatusCode.Conflict, report.StatusCode);
						}
				}

				// The limit is per reporter: bob still has his own budget.
				using var bobReport = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/reports",
						new FileChapterReportRequest(ChapterReportReasons.Spam, null),
						$"chapter-report-rl-bob-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, bobReport.StatusCode);
		}

		[Fact]
		public async Task Reports_RejectMessageReferencesFromAnotherChapter()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				using var sent = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest("Сообщение первого чаптера"),
						$"chapter-message-x1-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
				var ownMessage = await sent.Content.ReadFromJsonAsync<ChapterMessageView>();

				// A second, independent chapter with its own message.
				var otherUsers = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var otherAlice = await LoginAsync(otherUsers.Inviter);
				using var otherBob = await LoginAsync(otherUsers.Invitee);
				var otherChapterId = await CreateChapterAsync(otherAlice, otherBob, otherUsers.Invitee);
				using var otherSent = await SendAsync(
						otherBob,
						HttpMethod.Post,
						$"/api/chapters/{otherChapterId}/messages",
						new SendChapterMessageRequest("Сообщение другого чаптера"),
						$"chapter-message-x2-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, otherSent.StatusCode);
				var foreignMessage = await otherSent.Content.ReadFromJsonAsync<ChapterMessageView>();

				using var admin = await LoginAsync("admin");
				using var beforeList = await admin.GetAsync($"/api/admin/reports?status=submitted");
				var before = (await beforeList.Content.ReadFromJsonAsync<List<AdminChapterReportView>>())!
						.Count(report => report.ChapterId == chapterId);

				// A foreign message id is rejected with a neutral validation problem — nothing is persisted.
				foreach (var referenceSet in new[] { new[] { foreignMessage!.MessageId }, new[] { ownMessage!.MessageId, foreignMessage.MessageId } })
				{
						using var foreign = await SendAsync(
								alice,
								HttpMethod.Post,
								$"/api/chapters/{chapterId}/reports",
								new FileChapterReportRequest(ChapterReportReasons.Harassment, referenceSet),
								$"chapter-report-foreign-{Guid.NewGuid():N}");
						Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
						Assert.Equal("application/problem+json", foreign.Content.Headers.ContentType?.MediaType);
				}

				using var afterList = await admin.GetAsync($"/api/admin/reports?status=submitted");
				var after = (await afterList.Content.ReadFromJsonAsync<List<AdminChapterReportView>>())!
						.Count(report => report.ChapterId == chapterId);
				Assert.Equal(before, after);

				// Referencing only the chapter's own messages keeps working.
				using var valid = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/reports",
						new FileChapterReportRequest(ChapterReportReasons.Harassment, new[] { ownMessage!.MessageId }),
						$"chapter-report-valid-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
		}

		[Fact]
		public async Task MessageSend_AfterExit_ReturnsForbiddenProblemNotConflict()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				using var exit = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/exit",
						new ChapterVersionRequest(1),
						$"chapter-exit-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, exit.StatusCode);

				// The gateway must map the grain's contact_prevented code to the 403 problem
				// (parity with the grain gate), never to a 409 conflict.
				using var afterExit = await SendAsync(
						alice,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest("после выхода"),
						$"chapter-message-post-exit-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Forbidden, afterExit.StatusCode);
				Assert.Equal("application/problem+json", afterExit.Content.Headers.ContentType?.MediaType);
				using (var document = JsonDocument.Parse(await afterExit.Content.ReadAsStringAsync()))
				{
						Assert.Equal(403, document.RootElement.GetProperty("status").GetInt32());
				}

				using var bobAfterExit = await SendAsync(
						bob,
						HttpMethod.Post,
						$"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest("после выхода"),
						$"chapter-message-post-exit-bob-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Forbidden, bobAfterExit.StatusCode);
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
						new PairInvitationCreateRequest(invitee, true, true, "privacy-v1", "ru"));
				Assert.Equal(HttpStatusCode.Created, create.StatusCode);
				var invitation = await create.Content.ReadFromJsonAsync<PairInvitationCreateView>();
				Assert.NotNull(invitation);

				using var accept = await bob.PostAsJsonAsync(
						$"/api/pair-invitations/{invitation.InvitationId}/accept",
						new PairInvitationAcceptRequest(invitation.Token, true, true, "privacy-v1", "en"));
				Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
				var accepted = await accept.Content.ReadFromJsonAsync<PairInvitationAcceptView>();
				Assert.NotNull(accepted);
				return accepted.ChapterId;
		}

		private static Task<HttpResponseMessage> SendAsync<T>(
				HttpClient client,
				HttpMethod method,
				string path,
				T body,
				string idempotencyKey)
		{
				var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
				request.Headers.Add("Idempotency-Key", idempotencyKey);
				return client.SendAsync(request);
		}
}
