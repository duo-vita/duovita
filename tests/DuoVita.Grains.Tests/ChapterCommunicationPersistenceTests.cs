using System.Text.Json;
using DuoVita.Contracts;
using DuoVita.Application;
using DuoVita.Infrastructure.Persistence;
using DuoVita.Infrastructure.Retention;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>Feature #52 persistence: atomic commits, retention and deletion rules (T006).</summary>
public sealed class ChapterCommunicationPersistenceTests : IAsyncLifetime
{
		private const string ChapterId = "comm-chapter-1";

		private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

		public Task InitializeAsync() => _container.StartAsync();

		public async Task DisposeAsync() => await _container.DisposeAsync();

		[Fact]
		public async Task MessageCommit_IsAtomicAssignsSeqAndReplaysByIdempotencyKey()
		{
				await MigrateAsync();
				await SeedChapterAsync(lifecycle: "arrival");

				await using (var dbContext = CreateContext())
				{
						var store = new WorldStateStore(dbContext);
						var first = await store.CommitChapterMessageAsync(Commit("m1", "Первое"), CancellationToken.None);
						Assert.Equal(ChapterMessageCommitStatus.Committed, first.Status);
						Assert.Equal(1, first.ReplayedSeq);

						var second = await store.CommitChapterMessageAsync(Commit("m2", "Второе"), CancellationToken.None);
						Assert.Equal(ChapterMessageCommitStatus.Committed, second.Status);
						Assert.Equal(2, second.ReplayedSeq);

						// Same participant, same key and fingerprint: stored response, no new row.
						var replay = await store.CommitChapterMessageAsync(Commit("m1", "Первое"), CancellationToken.None);
						Assert.Equal(ChapterMessageCommitStatus.Replayed, replay.Status);
						Assert.Equal(1, replay.ReplayedSeq);

						// Another participant reusing the key: definitive conflict without the stored response.
						var foreign = await store.CommitChapterMessageAsync(
								Commit("m1", "Первое", sender: "bob"), CancellationToken.None);
						Assert.Equal(ChapterMessageCommitStatus.IdempotencyConflict, foreign.Status);
						Assert.Null(foreign.ReplayedSeq);
				}

				await using var verify = CreateContext();
				var messages = await verify.ChapterMessages.OrderBy(message => message.Seq).ToListAsync();
				Assert.Equal(2, messages.Count);
				Assert.Equal([1L, 2L], messages.Select(message => message.Seq));
		}

		[Fact]
		public async Task MessageCommit_RejectsWhenContactBecomesTerminal()
		{
				await MigrateAsync();
				await SeedChapterAsync(lifecycle: "ended");

				await using var dbContext = CreateContext();
				var result = await new WorldStateStore(dbContext)
						.CommitChapterMessageAsync(Commit("m1", "Любой текст"), CancellationToken.None);
				Assert.Equal(ChapterMessageCommitStatus.ContactPrevented, result.Status);
		}

				[Fact]
		public async Task Retention_RetainsUnresolvedEvidenceAndDeletesExpiredResolvedEvidence()
		{
				await MigrateAsync();
				await SeedChapterAsync("ended");
				var now = DateTimeOffset.UtcNow;

				// m1: old and unreferenced - plain retention window applies.
				// m2/m3: referenced by an UNRESOLVED report - retained despite the old age (FR-111).
				// m4: referenced by a RESOLVED report whose evidence window elapsed - deleted.
				// m5: referenced by a RESOLVED report resolved within the window - retained.
				var m1 = Guid.NewGuid();
				var m2 = Guid.NewGuid();
				var m3 = Guid.NewGuid();
				var m4 = Guid.NewGuid();
				var m5 = Guid.NewGuid();
				var unresolvedReportId = Guid.NewGuid();
				var resolvedExpiredReportId = Guid.NewGuid();
				var resolvedRecentReportId = Guid.NewGuid();

				await using (var dbContext = CreateContext())
				{
						dbContext.ChapterMessages.AddRange(
								new ChapterMessageEntity { MessageId = m1, WorldId = ChapterId, Seq = 1, SenderUserName = "bob", SenderParticipantId = "participant-bob", Body = "m1", CreatedAtUtc = now.AddDays(-200) },
								new ChapterMessageEntity { MessageId = m2, WorldId = ChapterId, Seq = 2, SenderUserName = "bob", SenderParticipantId = "participant-bob", Body = "m2", CreatedAtUtc = now.AddDays(-200) },
								new ChapterMessageEntity { MessageId = m3, WorldId = ChapterId, Seq = 3, SenderUserName = "bob", SenderParticipantId = "participant-bob", Body = "m3", CreatedAtUtc = now.AddDays(-200) },
								new ChapterMessageEntity { MessageId = m4, WorldId = ChapterId, Seq = 4, SenderUserName = "bob", SenderParticipantId = "participant-bob", Body = "m4", CreatedAtUtc = now.AddDays(-1) },
								new ChapterMessageEntity { MessageId = m5, WorldId = ChapterId, Seq = 5, SenderUserName = "bob", SenderParticipantId = "participant-bob", Body = "m5", CreatedAtUtc = now.AddDays(-200) });
						dbContext.ChapterReports.AddRange(
								new ChapterReportEntity { ReportId = unresolvedReportId, WorldId = ChapterId, ReporterUserName = "alice", ReporterParticipantId = "participant-alice", ReasonCode = ChapterReportReasons.Harassment, MessageIdsJson = JsonSerializer.Serialize(new[] { m2, m4 }), Status = "submitted", CreatedAtUtc = now.AddDays(-3) },
								new ChapterReportEntity { ReportId = resolvedExpiredReportId, WorldId = ChapterId, ReporterUserName = "alice", ReporterParticipantId = "participant-alice", ReasonCode = ChapterReportReasons.Spam, MessageIdsJson = JsonSerializer.Serialize(new[] { m3 }), Status = "resolved", DecisionNote = "closed", ResolvedBy = "admin", CreatedAtUtc = now.AddDays(-120), ResolvedAtUtc = now.AddDays(-100) },
								new ChapterReportEntity { ReportId = resolvedRecentReportId, WorldId = ChapterId, ReporterUserName = "bob", ReporterParticipantId = "participant-bob", ReasonCode = ChapterReportReasons.Other, MessageIdsJson = JsonSerializer.Serialize(new[] { m5 }), Status = "resolved", DecisionNote = "closed", ResolvedBy = "admin", CreatedAtUtc = now.AddDays(-6), ResolvedAtUtc = now.AddDays(-5) });
						dbContext.OperatorAuditEntries.Add(new OperatorAuditEntryEntity { AuditEntryId = Guid.NewGuid(), ActorUserName = "admin", Action = AdminModerationService.EvidenceViewedAction, SubjectId = unresolvedReportId.ToString(), CreatedAtUtc = now.AddDays(-400) });
						await dbContext.SaveChangesAsync();
				}

				await using (var sweepContext = CreateContext())
				{
						var removed = await new ChapterCommunicationRetentionService(
								sweepContext,
								Options.Create(new ChapterCommunicationOptions()),
								NullLogger<ChapterCommunicationRetentionService>.Instance).SweepAsync(now, CancellationToken.None);
						// m1 (age window) + m3 (expired resolved evidence) + one expired audit entry.
						Assert.Equal(3, removed);
				}

				await using var verify = CreateContext();
				var remaining = (await verify.ChapterMessages.ToListAsync()).Select(message => message.MessageId).ToHashSet();
				Assert.Equal(new HashSet<Guid> { m2, m4, m5 }, remaining);
				Assert.Empty(await verify.OperatorAuditEntries.ToListAsync());

				// Unresolved evidence stays fully readable.
				var unresolvedEvidence = await new WorldReadModel(verify)
						.GetChapterReportEvidenceAsync(unresolvedReportId, CancellationToken.None);
				Assert.NotNull(unresolvedEvidence);
				Assert.False(unresolvedEvidence!.ContentRemoved);
				Assert.Equal(new HashSet<Guid> { m2, m4 }, unresolvedEvidence.ReferencedMessageIds.ToHashSet());

				// Expired resolved evidence is reduced to the minimal record with the marker.
				var expiredEvidence = await new WorldReadModel(verify)
						.GetChapterReportEvidenceAsync(resolvedExpiredReportId, CancellationToken.None);
				Assert.NotNull(expiredEvidence);
				Assert.True(expiredEvidence!.ContentRemoved);
				Assert.Empty(expiredEvidence.Messages);
				Assert.Equal([m3], expiredEvidence.ReferencedMessageIds);
		}

		[Fact]
		public async Task ChapterDeletion_RemovesMessagesAndKeepsTheMinimalReportRecord()
		{
				await MigrateAsync();
				await SeedChapterAsync("ended");
				var reportId = Guid.NewGuid();
				var messageId = Guid.NewGuid();

				await using (var dbContext = CreateContext())
				{
						dbContext.ChapterMessages.Add(new ChapterMessageEntity
						{
								MessageId = messageId,
								WorldId = ChapterId,
								Seq = 1,
								SenderUserName = "bob",
								SenderParticipantId = "participant-bob",
								Body = "Текст сообщения",
								CreatedAtUtc = DateTimeOffset.UtcNow,
						});
						dbContext.ChapterReports.Add(new ChapterReportEntity
						{
								ReportId = reportId,
								WorldId = ChapterId,
								ReporterUserName = "alice",
								ReporterParticipantId = "participant-alice",
								ReasonCode = ChapterReportReasons.Spam,
								MessageIdsJson = JsonSerializer.Serialize(new[] { messageId }),
								Status = "submitted",
								CreatedAtUtc = DateTimeOffset.UtcNow,
						});
						await dbContext.SaveChangesAsync();

						// Chapter deletion: messages cascade, reports survive without a foreign key (FR-111).
						await dbContext.Worlds.Where(world => world.WorldId == ChapterId).ExecuteDeleteAsync();
						dbContext.ChangeTracker.Clear();
				}

				await using var after = CreateContext();
				Assert.Empty(await after.ChapterMessages.ToListAsync());
				var keptReport = await after.ChapterReports.SingleAsync(report => report.ReportId == reportId);
				Assert.Equal("submitted", keptReport.Status);
		}

		[Fact]
		public async Task EvidenceQueries_NeverRenderForeignChapterContent()
		{
				await MigrateAsync();
				await SeedChapterAsync(lifecycle: "ended");
				await SeedChapterAsync(lifecycle: "ended", worldId: ForeignChapterId);

				var foreignMessageId = Guid.NewGuid();
				var reportId = Guid.NewGuid();
				await using (var dbContext = CreateContext())
				{
						// The referenced message lives in another chapter; the report record (simulating a
						// stale/corrupted stored row) references it from a different chapter.
						dbContext.ChapterMessages.Add(new ChapterMessageEntity
						{
								MessageId = foreignMessageId,
								WorldId = ForeignChapterId,
								Seq = 1,
								SenderUserName = "bob",
								SenderParticipantId = "participant-bob",
								Body = "Сообщение другого чаптера",
								CreatedAtUtc = DateTimeOffset.UtcNow,
						});
						dbContext.ChapterReports.Add(new ChapterReportEntity
						{
								ReportId = reportId,
								WorldId = ChapterId,
								ReporterUserName = "alice",
								ReporterParticipantId = "participant-alice",
								ReasonCode = ChapterReportReasons.Harassment,
								MessageIdsJson = JsonSerializer.Serialize(new[] { foreignMessageId }),
								Status = "submitted",
								CreatedAtUtc = DateTimeOffset.UtcNow,
						});
						await dbContext.SaveChangesAsync();
				}

				var readModel = new WorldReadModel(CreateContext());

				// The evidence surface must not render the foreign chapter's content.
				var evidence = await readModel.GetChapterReportEvidenceAsync(reportId, CancellationToken.None);
				Assert.NotNull(evidence);
				Assert.Equal([foreignMessageId], evidence!.ReferencedMessageIds);
				Assert.Empty(evidence.Messages);
				Assert.True(evidence.ContentRemoved);

				// The report list must not treat the foreign message as retained evidence either.
				var listed = Assert.Single(
						await readModel.ListChapterReportsAsync(null, 50, CancellationToken.None),
						report => report.ReportId == reportId);
				Assert.False(listed.ContentRetained);
		}

		private const string ForeignChapterId = "comm-chapter-foreign";

		[Fact]
		public async Task ResolveChapterReport_UpdatesOnlySubmittedReports()
		{
				await MigrateAsync();
				var firstId = Guid.NewGuid();
				var secondId = Guid.NewGuid();
				await using (var dbContext = CreateContext())
				{
						dbContext.ChapterReports.AddRange(
								new ChapterReportEntity
								{
										ReportId = firstId,
										WorldId = ChapterId,
										ReporterUserName = "alice",
										ReporterParticipantId = "participant-alice",
										ReasonCode = ChapterReportReasons.Other,
										MessageIdsJson = "[]",
										Status = "submitted",
										CreatedAtUtc = DateTimeOffset.UtcNow,
								},
								new ChapterReportEntity
								{
										ReportId = secondId,
										WorldId = ChapterId,
										ReporterUserName = "bob",
										ReporterParticipantId = "participant-bob",
										ReasonCode = ChapterReportReasons.Other,
										MessageIdsJson = "[]",
										Status = "resolved",
										CreatedAtUtc = DateTimeOffset.UtcNow,
								});
						await dbContext.SaveChangesAsync();
				}

				var now = DateTimeOffset.UtcNow;
				await using (var dbContext = CreateContext())
				{
						var store = new WorldStateStore(dbContext);
						Assert.True(await store.ResolveChapterReportAsync(
								new ChapterReportResolution(firstId, "admin", "Reviewed and closed.", now),
								CancellationToken.None));
						// Resolving an unknown or already resolved report is a definitive no-op.
						Assert.False(await store.ResolveChapterReportAsync(
								new ChapterReportResolution(secondId, "admin", "Again", now),
								CancellationToken.None));
						Assert.False(await store.ResolveChapterReportAsync(
								new ChapterReportResolution(Guid.NewGuid(), "admin", "Unknown", now),
								CancellationToken.None));
				}

				await using var verify = CreateContext();
				var resolved = await verify.ChapterReports.SingleAsync(report => report.ReportId == firstId);
				Assert.Equal("resolved", resolved.Status);
				Assert.Equal("Reviewed and closed.", resolved.DecisionNote);
				Assert.Equal("admin", resolved.ResolvedBy);
				Assert.NotNull(resolved.ResolvedAtUtc);
		}

		private static ChapterMessageCommit Commit(
				string key,
				string body,
				string sender = "alice") => new(
				new ChapterMessageRecord(
						Guid.NewGuid(),
						ChapterId,
						0,
						sender,
						sender == "alice" ? "participant-alice" : "participant-bob",
						body,
						DateTimeOffset.UtcNow),
				"key-" + key,
				"fingerprint-" + key + "-" + sender,
				null);

		private async Task MigrateAsync()
		{
				await using var dbContext = CreateContext();
				await dbContext.Database.MigrateAsync();
		}

		/// <summary>A minimal chapter row so the message commit's contact-prevention check can run.</summary>
		private async Task SeedChapterAsync(string lifecycle, string? worldId = null)
		{
				await using var dbContext = CreateContext();
				dbContext.Worlds.Add(new WorldEntity
				{
						WorldId = worldId ?? ChapterId,
						Version = 1,
						Lifecycle = lifecycle,
						Currency = "DV",
						CreatedAtUtc = DateTimeOffset.UtcNow,
				});
				await dbContext.SaveChangesAsync();
		}

		private DuoVitaDbContext CreateContext() => new(
				new DbContextOptionsBuilder<DuoVitaDbContext>()
						.UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
						.Options);
}
