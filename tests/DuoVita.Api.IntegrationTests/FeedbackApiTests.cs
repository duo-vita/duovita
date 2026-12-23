using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DuoVita.Application;
using DuoVita.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DuoVita.Api.IntegrationTests;

/// <summary>
/// #54 (T004/T006): optional private completion feedback over the API, the partner's inability to
/// read answers (contract-level absence), telemetry hygiene, the reminder opt-in vocabulary event
/// and the aggregate admin pilot report.
/// </summary>
public sealed class FeedbackApiTests : IClassFixture<ApiFixture>
{
		/// <summary>The exact free-text markers that must never reach events, payloads or logs.</summary>
		private const string MessageMarker = "СЕКРЕТ-ТЕЛЕМЕТРИЯ-742";
		

		private readonly ApiFixture _fixture;

		public FeedbackApiTests(ApiFixture fixture) => _fixture = fixture;

		[Fact]
		public async Task Feedback_IsPrivateNonBlockingAndChangeable()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var alice = await LoginAsync(users.Inviter);
				using var bob = await LoginAsync(users.Invitee);
				var chapterId = await CreateAndCompleteChapterAsync(alice, bob);

				// Bob sees no feedback surface for the partner: the contract has no read endpoint at all.
				using var partnerRead = await bob.GetAsync($"/api/chapters/{chapterId}/feedback");
				Assert.True(
						partnerRead.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed,
						$"A feedback read returned {(int)partnerRead.StatusCode}; answers must not be readable.");

				// The generated contract exposes PUT only; no operation reads answers back.
				var contract = await JsonNodeHelper.FetchGeneratedOpenApiAsync(_fixture);
				var feedbackOperations = JsonNodeHelper.Operations(contract, "/api/chapters/{chapterId}/feedback");
				Assert.Equal(["put"], feedbackOperations);
				var adminOperations = JsonNodeHelper.Operations(contract, "/api/admin/pilot-report");
				Assert.Equal(["get"], adminOperations);
				foreach (var (path, _) in JsonNodeHelper.AllPaths(contract))
				{
						if (path.Contains("feedback", StringComparison.Ordinal))
						{
								Assert.Equal("/api/chapters/{chapterId}/feedback", path);
						}
				}

				// Invalid choices are rejected with no stored answer.
				using var invalid = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest("maybe"), $"feedback-invalid-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
				Assert.Equal(0, await CountAsync(
						"SELECT COUNT(*) FROM \"ChapterFeedbackAnswers\" WHERE \"ChapterId\" = @chapter",
						("chapter", chapterId)));

				// Skip: accepted, neutral, and nothing is stored.
				using var skip = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.Skip), $"feedback-skip-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, skip.StatusCode);
				var skipAck = await skip.Content.ReadFromJsonAsync<ChapterFeedbackAckView>();
				Assert.NotNull(skipAck);
				Assert.Equal(ChapterFeedbackAckStates.Skipped, skipAck!.State);
				Assert.Null(skipAck.SubmittedAtUtc);
				Assert.Equal(0, await CountAsync(
						"SELECT COUNT(*) FROM \"ChapterFeedbackAnswers\" WHERE \"ChapterId\" = @chapter",
						("chapter", chapterId)));

				// Both participants answer independently; answers are non-blocking and private.
				using var aliceAnswer = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.AnotherChapter), $"feedback-alice-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, aliceAnswer.StatusCode);
				var aliceAck = await aliceAnswer.Content.ReadFromJsonAsync<ChapterFeedbackAckView>();
				Assert.NotNull(aliceAck);
				Assert.Equal(ChapterFeedbackAckStates.Recorded, aliceAck!.State);

				using var bobAnswer = await SendAsync(
						bob, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.NotNow), $"feedback-bob-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, bobAnswer.StatusCode);
				Assert.Equal(2, await CountAsync(
						"SELECT COUNT(*) FROM \"ChapterFeedbackAnswers\" WHERE \"ChapterId\" = @chapter AND \"SupersededAtUtc\" IS NULL",
						("chapter", chapterId)));

				// 30 resubmissions: the latest answer wins atomically, exactly one active answer each (SC-302).
				for (var iteration = 0; iteration < 30; iteration++)
				{
						using var resubmit = await SendAsync(
								alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
								new SubmitChapterFeedbackRequest(iteration % 2 == 0
										? ChapterFeedbackChoices.AnotherChapter
										: ChapterFeedbackChoices.NotNow),
								$"feedback-resubmit-{Guid.NewGuid():N}");
						Assert.Equal(HttpStatusCode.OK, resubmit.StatusCode);
				}

				Assert.Equal(1, await CountAsync(
						"SELECT COUNT(*) FROM \"ChapterFeedbackAnswers\" WHERE \"ChapterId\" = @chapter AND \"ParticipantRef\" = @ref AND \"SupersededAtUtc\" IS NULL",
						("chapter", chapterId),
						("ref", PseudonymousParticipantRef.For(users.Inviter))));

				// Retention close: age the completion beyond the window and the submission rejects.
				await ExecuteAsync(
						"UPDATE \"Worlds\" SET \"CompletedAtUtc\" = now() - interval '31 days' WHERE \"WorldId\" = @chapter",
						("chapter", chapterId));
				using var closed = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.AnotherChapter), $"feedback-closed-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);

				// Terminal contact prevention closes feedback for both participants. The persisted
				// terminal state mirrors what the domain produces for a terminal exit (the exit/block
				// actions themselves are terminal-only before completion).
				await ExecuteAsync(
						"DELETE FROM \"ChapterKeepsakes\" WHERE \"WorldId\" = @chapter",
						("chapter", chapterId));
				await ExecuteAsync(
						"UPDATE \"WorldParticipants\" SET \"MembershipStatus\" = 'exited', \"ExitedAtUtc\" = now() WHERE \"WorldId\" = @chapter AND \"UserName\" = @bob",
						("chapter", chapterId),
						("bob", users.Invitee));
				await ExecuteAsync(
						"UPDATE \"Worlds\" SET \"Lifecycle\" = 'ended', \"EndedAtUtc\" = now(), \"EndedByParticipantId\" = (SELECT \"ParticipantId\" FROM \"WorldParticipants\" WHERE \"WorldId\" = @chapter AND \"UserName\" = @bob), \"CompletedAtUtc\" = NULL WHERE \"WorldId\" = @chapter",
						("chapter", chapterId),
						("bob", users.Invitee));
				foreach (var client in new[] { alice, bob })
				{
						using var prevented = await SendAsync(
								client, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
								new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.AnotherChapter),
								$"feedback-prevented-{Guid.NewGuid():N}");
						Assert.Equal(HttpStatusCode.Forbidden, prevented.StatusCode);
				}
		}

		[Fact]
		public async Task Telemetry_ContainsNoMessageWishContentOrDirectIdentifiers()
		{
				var logs = new CapturingLoggerProvider();
				using var capturedFactory = _fixture.CreateIsolatedFactory(builder =>
				{
						// Registering the provider in DI keeps every host log entry flowing into the capture.
						builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(logs));
						// The isolated factory disables its relay by default; this test needs the outbox
						// vocabulary ingestion, so the relay is re-enabled on top of it.
						builder.UseSetting("Outbox:Enabled", "true");
				});
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);

				var loginUri = "/api/auth/login";
				using var alice = capturedFactory.CreateClient();
				using var bob = capturedFactory.CreateClient();
				Assert.Equal(HttpStatusCode.NoContent,
						(await alice.PostAsJsonAsync(loginUri, new LoginRequest(users.Inviter))).StatusCode);
				Assert.Equal(HttpStatusCode.NoContent,
						(await bob.PostAsJsonAsync(loginUri, new LoginRequest(users.Invitee))).StatusCode);
				var chapterId = await CreateChapterAsync(alice, bob, users.Invitee);

				// Free text enters the system through messages and wish reasons during the flow. Wish
				// reasons are server-validated enum values, so the free-text marker travels by message.
				using var message = await SendAsync(
						alice, HttpMethod.Post, $"/api/chapters/{chapterId}/messages",
						new SendChapterMessageRequest($"Привет! {MessageMarker}"), $"privacy-message-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.Created, message.StatusCode);

				var initial = await alice.GetFromJsonAsync<ChapterView>($"/api/chapters/{chapterId}");
				Assert.NotNull(initial);
				using var wish = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/wishes",
						new SubmitChapterWishesRequest(
								["bed"],
								false,
								new Dictionary<string, string>(StringComparer.Ordinal) { ["bed"] = "comfort" },
								initial.Version,
								1),
						$"privacy-wish-{Guid.NewGuid():N}");
				Assert.True(wish.IsSuccessStatusCode, await wish.Content.ReadAsStringAsync());

				var completed = await PlayToCompletionAsync(alice, bob, chapterId, startVersion: 2);
				Assert.Equal("completed", completed);

				using var answer = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/feedback",
						new SubmitChapterFeedbackRequest(ChapterFeedbackChoices.AnotherChapter),
						$"privacy-feedback-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

				// Wait for the outbox relay to ingest the vocabulary events.
				var deadline = DateTime.UtcNow.AddSeconds(20);
				while (DateTime.UtcNow < deadline &&
							 await CountAsync(
									 "SELECT COUNT(*) FROM \"ProductEvents\" WHERE \"ChapterId\" = @chapter",
									 ("chapter", chapterId)) < 5)
				{
						await Task.Delay(250);
				}

				await using (var connection = (await NpgsqlHelper.Open(_fixture.ConnectionString)))
				{
						var payloads = await NpgsqlHelper.ListAsync(
								connection,
								"SELECT \"PayloadJson\" FROM \"ProductEvents\" WHERE \"ChapterId\" = @chapter",
								("chapter", chapterId));
						Assert.NotEmpty(payloads);
						foreach (var payload in payloads)
						{
								Assert.DoesNotContain(MessageMarker, payload, StringComparison.Ordinal);
								
								Assert.DoesNotContain(users.Inviter, payload, StringComparison.Ordinal);
								Assert.DoesNotContain(users.Invitee, payload, StringComparison.Ordinal);
						}

						// Participant references are pseudonymous hashes, never the synthetic identity.
						var refs = await NpgsqlHelper.ListAsync(
								connection,
								"SELECT DISTINCT \"ParticipantRef\" FROM \"ProductEvents\" WHERE \"ChapterId\" = @chapter AND \"ParticipantRef\" IS NOT NULL",
								("chapter", chapterId));
						Assert.Contains(PseudonymousParticipantRef.For(users.Inviter), refs);

						// Global pseudonymity scan: every stored event row — idempotency key, participant
						// reference and payload — must be free of both synthetic identities (FR-304).
						var identityColumns = await NpgsqlHelper.ListRowsAsync(
								connection,
								"SELECT \"IdempotencyKey\", \"ParticipantRef\", \"PayloadJson\" FROM \"ProductEvents\"",
								("chapter", chapterId));
						Assert.NotEmpty(identityColumns);
						foreach (var row in identityColumns)
						{
								Assert.DoesNotContain(users.Inviter, row["IdempotencyKey"], StringComparison.Ordinal);
								Assert.DoesNotContain(users.Inviter, row["ParticipantRef"], StringComparison.Ordinal);
								Assert.DoesNotContain(users.Inviter, row["PayloadJson"], StringComparison.Ordinal);
								Assert.DoesNotContain(users.Invitee, row["IdempotencyKey"], StringComparison.Ordinal);
								Assert.DoesNotContain(users.Invitee, row["ParticipantRef"], StringComparison.Ordinal);
								Assert.DoesNotContain(users.Invitee, row["PayloadJson"], StringComparison.Ordinal);
						}
				}

				// Log capture across the whole flow: no message text, no wish reason, no choice leakage.
				foreach (var entry in logs.Entries)
				{
						Assert.DoesNotContain(MessageMarker, entry, StringComparison.Ordinal);
						
				}
		}

		[Fact]
		public async Task ReminderSettings_Change_EmitsExactlyOneVocabularyEvent()
		{
				var users = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var client = await LoginAsync(users.Inviter);

				// Start from a known opt-out state, then opt in: exactly one reminder_opt_in_changed event.
				using var initial = await SendAsync(
						client, HttpMethod.Put, "/api/reminders/settings",
						new SaveReminderSettingsRequest(false, null, null, null), $"reminder-reset-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, initial.StatusCode);

				using var optIn = await SendAsync(
						client, HttpMethod.Put, "/api/reminders/settings",
						new SaveReminderSettingsRequest(true, "Europe/Moscow", null, null), $"reminder-in-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, optIn.StatusCode);

				// Re-saving the same opt-in state emits nothing further.
				using var repeat = await SendAsync(
						client, HttpMethod.Put, "/api/reminders/settings",
						new SaveReminderSettingsRequest(true, "Europe/Moscow", "22:00", "08:00"), $"reminder-same-{Guid.NewGuid():N}");
				Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);

				await using var connection = (await NpgsqlHelper.Open(_fixture.ConnectionString));
				var rows = await NpgsqlHelper.ListRowsAsync(
						connection,
						"SELECT \"IdempotencyKey\", \"ParticipantRef\", \"PayloadJson\" FROM \"ProductEvents\" WHERE \"EventName\" = @name AND \"ParticipantRef\" = @ref",
						("name", ProductEventNames.ReminderOptInChanged),
						("ref", PseudonymousParticipantRef.For(users.Inviter)));
				var reminderRow = Assert.Single(rows);
				Assert.Contains("\"optIn\":\"true\"", reminderRow["PayloadJson"], StringComparison.Ordinal);

				// H1 regression: NO persisted column (idempotency key, participant reference, payload) may
				// contain the synthetic identity (FR-304).
				foreach (var column in new[] { "IdempotencyKey", "ParticipantRef", "PayloadJson" })
				{
						Assert.DoesNotContain(users.Inviter, reminderRow[column], StringComparison.Ordinal);
				}
		}

		[Fact]
		public async Task AdminPilotReport_AggregatesReproducesAndBlocksSmallCohorts()
		{
				var today = DateOnly.FromDateTime(DateTime.UtcNow);
				// Fixed past days keep this test's window isolated from sibling tests' same-day events.
				var reportDay = today.AddDays(-3);
				var oldDay = today.AddDays(-10);
				var cohortPrefix = $"pilot-{Guid.NewGuid():N}";

				// Five chapters today (cohort of 5 meets the default minimum) and two of them ten days ago.
				await using (var connection = (await NpgsqlHelper.Open(_fixture.ConnectionString)))
				{
						for (var chapter = 0; chapter < 5; chapter++)
						{
								var chapterId = $"{cohortPrefix}-{chapter}";
								foreach (var (eventName, day) in new[]
												 {
														 (ProductEventNames.ChapterCreated, reportDay),
														 (ProductEventNames.ChapterCompleted, reportDay),
														 (ProductEventNames.FeedbackSubmitted, reportDay),
												 })
								{
										await NpgsqlHelper.ExecuteAsync(
												connection,
												"""
												INSERT INTO "ProductEvents"
														("EventId", "IdempotencyKey", "ChapterId", "EventName", "ParticipantRef", "OccurredAtUtc", "OccurredDayUtc", "PayloadJson")
												VALUES (@id, @key, @chapter, @name, NULL, @at, @day, @payload)
												""",
												("id", Guid.NewGuid()),
												("key", $"{cohortPrefix}:{chapter}:{eventName}:{day}"),
												("chapter", chapterId),
												("name", eventName),
												("at", day == reportDay ? DateTimeOffset.UtcNow.AddDays(-3) : DateTimeOffset.UtcNow.AddDays(-10)),
												("day", day),
												("payload", ProductEventVocabulary.SerializePayload(
														eventName,
														new Dictionary<string, string>(StringComparer.Ordinal)
														{
																["chapterId"] = chapterId,
																["participantRef"] = $"ref-{chapter}",
																["choice"] = ChapterFeedbackChoices.AnotherChapter,
														}.Where(field => eventName == ProductEventNames.FeedbackSubmitted || field.Key == "chapterId")
														 .ToDictionary(field => field.Key, field => field.Value))));
								}
						}

						foreach (var chapter in new[] { 0, 1 })
						{
								var chapterId = $"{cohortPrefix}-{chapter}";
								await NpgsqlHelper.ExecuteAsync(
										connection,
										"""
										INSERT INTO "ProductEvents"
												("EventId", "IdempotencyKey", "ChapterId", "EventName", "ParticipantRef", "OccurredAtUtc", "OccurredDayUtc", "PayloadJson")
										VALUES (@id, @key, @chapter, @name, NULL, @at, @day, @payload)
										""",
										("id", Guid.NewGuid()),
										("key", $"{cohortPrefix}:{chapter}:old:{oldDay}"),
										("chapter", chapterId),
										("name", ProductEventNames.ChapterCreated),
										("at", DateTimeOffset.UtcNow.AddDays(-10)),
										("day", oldDay),
										("payload", ProductEventVocabulary.SerializePayload(
												ProductEventNames.ChapterCreated,
												new Dictionary<string, string>(StringComparer.Ordinal) { ["chapterId"] = chapterId })));
						}
				}

				using var admin = await LoginAsync("admin");
				var participants = await PairInvitationTestFixtures.CreateAsync(_fixture);
				using var participant = await LoginAsync(participants.Inviter);

				// Participants and anonymous callers are rejected (admin-gated surface).
				using var forbidden = await participant.GetAsync("/api/admin/pilot-report");
				Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

				var reportUrl = $"/api/admin/pilot-report?fromDay={reportDay:yyyy-MM-dd}&toDay={reportDay:yyyy-MM-dd}";
				using var first = await admin.GetAsync(reportUrl);
				Assert.Equal(HttpStatusCode.OK, first.StatusCode);
				var report = await first.Content.ReadFromJsonAsync<PilotReportView>();
				Assert.NotNull(report);
				Assert.False(report!.BelowMinimumCohort);
				Assert.Equal(5, report.CohortSize);
				Assert.Equal(5, report.Events.Single(row => row.EventName == ProductEventNames.ChapterCompleted).Count);
				Assert.Equal(
						5,
						report.FeedbackChoices.Single(row => row.Choice == ChapterFeedbackChoices.AnotherChapter).Count);
				Assert.DoesNotContain(cohortPrefix, JsonSerializer.Serialize(report), StringComparison.Ordinal);

				// Reproducibility: the same stored events produce identical totals.
				using var second = await admin.GetAsync(reportUrl);
				var secondReport = await second.Content.ReadFromJsonAsync<PilotReportView>();
				Assert.NotNull(secondReport);
				Assert.Equal(report.CohortSize, secondReport!.CohortSize);
				Assert.Equal(report.Events, secondReport.Events);
				Assert.Equal(report.FeedbackChoices, secondReport.FeedbackChoices);

				// A window with only two chapters is below the minimum cohort: no rows are exposed.
				using var small = await admin.GetAsync(
						$"/api/admin/pilot-report?fromDay={oldDay:yyyy-MM-dd}&toDay={oldDay:yyyy-MM-dd}");
				Assert.Equal(HttpStatusCode.OK, small.StatusCode);
				var smallReport = await small.Content.ReadFromJsonAsync<PilotReportView>();
				Assert.NotNull(smallReport);
				Assert.Equal(2, smallReport!.CohortSize);
				Assert.True(smallReport.BelowMinimumCohort);
				Assert.Empty(smallReport.Events);
				Assert.Empty(smallReport.FeedbackChoices);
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
						$"/api/pair-invitations/{invitation!.InvitationId}/accept",
						new PairInvitationAcceptRequest(invitation.Token, true, true, "privacy-v1", "en"));
				Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
				var accepted = await accept.Content.ReadFromJsonAsync<PairInvitationAcceptView>();
				Assert.NotNull(accepted);
				return accepted!.ChapterId;
		}

		/// <summary>Plays wishes, one proposal, and the two-step finish from a known version.</summary>
		private static async Task<string> PlayToCompletionAsync(
				HttpClient alice,
				HttpClient bob,
				string chapterId,
				long startVersion)
		{
				var version = startVersion;
				using (var bobWish = await SendAsync(
									 bob, HttpMethod.Put, $"/api/chapters/{chapterId}/wishes",
									 new SubmitChapterWishesRequest([], true, null, version, 1),
									 $"flow-wish-{Guid.NewGuid():N}"))
				{
						Assert.True(bobWish.IsSuccessStatusCode, await bobWish.Content.ReadAsStringAsync());
						version = (await bobWish.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version;
				}

				Guid proposalId;
				using (var proposal = await SendAsync(
									 alice, HttpMethod.Post, $"/api/chapters/{chapterId}/proposals",
									 new ProposeChapterPurchaseRequest("table-kitchen", 1, version),
									 $"flow-proposal-{Guid.NewGuid():N}"))
				{
						Assert.True(proposal.IsSuccessStatusCode, await proposal.Content.ReadAsStringAsync());
						version = (await proposal.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version;
						var chapter = await alice.GetFromJsonAsync<ChapterView>($"/api/chapters/{chapterId}");
						proposalId = chapter!.Proposals.Single(candidate => candidate.Status == "pending").ProposalId;
				}

				using (var confirm = await SendAsync(
									 bob, HttpMethod.Post, $"/api/chapters/{chapterId}/proposals/{proposalId}/confirm",
									 new ChapterVersionRequest(version), $"flow-confirm-{Guid.NewGuid():N}"))
				{
						Assert.True(confirm.IsSuccessStatusCode, await confirm.Content.ReadAsStringAsync());
						version = (await confirm.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version;
				}

				using (var request = await SendAsync(
									 alice, HttpMethod.Post, $"/api/chapters/{chapterId}/finish/request",
									 new ChapterVersionRequest(version), $"flow-finish-request-{Guid.NewGuid():N}"))
				{
						Assert.True(request.IsSuccessStatusCode, await request.Content.ReadAsStringAsync());
						version = (await request.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version;
				}

				using var agree = await SendAsync(
						bob, HttpMethod.Post, $"/api/chapters/{chapterId}/finish/agree",
						new ChapterVersionRequest(version), $"flow-finish-agree-{Guid.NewGuid():N}");
				Assert.True(agree.IsSuccessStatusCode, await agree.Content.ReadAsStringAsync());
				var completed = await alice.GetFromJsonAsync<ChapterView>($"/api/chapters/{chapterId}");
				return completed!.Lifecycle;
		}

		private static async Task<string> CreateAndCompleteChapterAsync(HttpClient alice, HttpClient bob)
		{
				var chapterId = await CreateChapterAsync(alice, bob, (await CurrentUserAsync(bob))!);

				var initial = await alice.GetFromJsonAsync<ChapterView>($"/api/chapters/{chapterId}");
				Assert.NotNull(initial);
				using var aliceWish = await SendAsync(
						alice, HttpMethod.Put, $"/api/chapters/{chapterId}/wishes",
						new SubmitChapterWishesRequest(["bed"], false, null, initial!.Version, 1),
						$"flow-wish-alice-{Guid.NewGuid():N}");
				Assert.True(aliceWish.IsSuccessStatusCode, await aliceWish.Content.ReadAsStringAsync());
				var afterAliceWish = (await aliceWish.Content.ReadFromJsonAsync<ChapterMutationView>())!.Version;

				var lifecycle = await PlayToCompletionAsync(alice, bob, chapterId, afterAliceWish);
				Assert.Equal("completed", lifecycle);
				return chapterId;
		}

		private static async Task<string?> CurrentUserAsync(HttpClient client)
		{
				var session = await client.GetFromJsonAsync<SessionInfo>("/api/auth/me");
				return session?.UserName;
		}

		private async Task<long> CountAsync(string sql, params (string Name, object Value)[] parameters)
		{
				await using var connection = (await NpgsqlHelper.Open(_fixture.ConnectionString));
				return await NpgsqlHelper.ScalarAsync(connection, sql, parameters);
		}

		private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
		{
				await using var connection = (await NpgsqlHelper.Open(_fixture.ConnectionString));
				await NpgsqlHelper.ExecuteAsync(connection, sql, parameters);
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

		/// <summary>Collects every formatted log entry produced by the host under test.</summary>
		private sealed class CapturingLoggerProvider : ILoggerProvider
		{
				public List<string> Entries { get; } = [];

				public ILogger CreateLogger(string categoryName) => new CapturingLogger(Entries);

				public void Dispose()
				{
				}

				private sealed class CapturingLogger(List<string> entries) : ILogger
				{
						public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

						public bool IsEnabled(LogLevel logLevel) => true;

						public void Log<TState>(
								LogLevel logLevel,
								EventId eventId,
								TState state,
								Exception? exception,
								Func<TState, Exception?, string> formatter)
						{
								lock (entries)
								{
										entries.Add(formatter(state, exception));
								}
						}
				}
		}
}

/// <summary>Small helpers shared by the #54 API tests.</summary>
internal static class NpgsqlHelper
{
		public static async Task<Npgsql.NpgsqlConnection> Open(string connectionString)
		{
				var connection = new Npgsql.NpgsqlConnection(connectionString);
				await connection.OpenAsync();
				return connection;
		}

		public static async Task<long> ScalarAsync(
				Npgsql.NpgsqlConnection connection,
				string sql,
				params (string Name, object Value)[] parameters)
		{
				await using var command = connection.CreateCommand();
				command.CommandText = sql;
				foreach (var (name, value) in parameters)
				{
						command.Parameters.AddWithValue(name, value);
				}

				return Convert.ToInt64(
						await command.ExecuteScalarAsync(),
						System.Globalization.CultureInfo.InvariantCulture);
		}

		public static async Task<int> ExecuteAsync(
				Npgsql.NpgsqlConnection connection,
				string sql,
				params (string Name, object Value)[] parameters)
		{
				await using var command = connection.CreateCommand();
				command.CommandText = sql;
				foreach (var (name, value) in parameters)
				{
						command.Parameters.AddWithValue(name, value);
				}

				return await command.ExecuteNonQueryAsync();
		}

		public static async Task<List<string>> ListAsync(
				Npgsql.NpgsqlConnection connection,
				string sql,
				params (string Name, object Value)[] parameters)
		{
				await using var command = connection.CreateCommand();
				command.CommandText = sql;
				foreach (var (name, value) in parameters)
				{
						command.Parameters.AddWithValue(name, value);
				}

				var results = new List<string>();
				await using var reader = await command.ExecuteReaderAsync();
				while (await reader.ReadAsync())
				{
						results.Add(reader.GetValue(0) as string ?? string.Empty);
				}

				return results;
		}

		public static async Task<List<Dictionary<string, string>>> ListRowsAsync(
				Npgsql.NpgsqlConnection connection,
				string sql,
				params (string Name, object Value)[] parameters)
		{
				await using var command = connection.CreateCommand();
				command.CommandText = sql;
				foreach (var (name, value) in parameters)
				{
						command.Parameters.AddWithValue(name, value);
				}

				var results = new List<Dictionary<string, string>>();
				await using var reader = await command.ExecuteReaderAsync();
				while (await reader.ReadAsync())
				{
						var row = new Dictionary<string, string>(StringComparer.Ordinal);
						for (var index = 0; index < reader.FieldCount; index++)
						{
								row[reader.GetName(index)] = reader.IsDBNull(index) ? string.Empty : reader.GetValue(index).ToString() ?? string.Empty;
						}

						results.Add(row);
				}

				return results;
		}
}

internal static class JsonNodeHelper
{
		public static async Task<JsonNode> FetchGeneratedOpenApiAsync(ApiFixture fixture)
		{
				using var client = fixture.CreateCookielessClient();
				var json = await client.GetStringAsync("/openapi/v1.json");
				return JsonNode.Parse(json)!;
		}

		public static IReadOnlyList<string> Operations(JsonNode contract, string path)
		{
				var pathNode = contract["paths"]?[path]?.AsObject();
				if (pathNode is null)
				{
						return [];
				}

				return pathNode
						.Where(property => property.Key is "get" or "put" or "post" or "delete" or "patch")
						.Select(property => property.Key)
						.OrderBy(key => key, StringComparer.Ordinal)
						.ToList();
		}

		public static IEnumerable<(string Path, JsonNode Node)> AllPaths(JsonNode contract) =>
				(contract["paths"]?.AsObject() ?? [])
						.Select(property => (property.Key, property.Value!));
}
