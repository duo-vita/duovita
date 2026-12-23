using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.Extensions.Options;

namespace DuoVita.Application;

/// <summary>Application use cases for the synthetic world slice. Every entry point re-checks authorization.</summary>
public sealed class WorldService(IWorldGateway gateway, IWorldReadModel readModel)
{
    public async Task<IReadOnlyList<WorldView>> ListWorldsAsync(SessionContext session, CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        return await readModel.ListWorldsAsync(userName, session.IsAdmin, cancellationToken);
    }

    public async Task<WorldView> GetWorldAsync(string worldId, SessionContext session, CancellationToken cancellationToken)
    {
        session.RequireUserName();
        if (!await readModel.IsLegacyWorldAsync(worldId, cancellationToken))
        {
            throw new DomainException(DomainErrorCode.NotFound, "World not found.");
        }

        var response = await gateway.GetAsync(worldId, cancellationToken);
        EnsureSucceeded(response);
        var world = response.World
            ?? throw new DomainException(DomainErrorCode.NotFound, "World not found.");
        WorldAuthorization.EnsureCanRead(world, session);
        return world;
    }

    public async Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        await GetWorldAsync(worldId, session, cancellationToken);
        return await readModel.ListPurchasesAsync(worldId, cancellationToken);
    }

    public async Task<PurchaseView> ProposeAsync(
        string worldId,
        ProposePurchaseRequest request,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        var world = await GetWorldAsync(worldId, session, cancellationToken);
        WorldAuthorization.EnsureParticipant(world, session);

        var key = IdempotencyKey.Parse(idempotencyKey);
        var command = new ProposeCommand(
            Guid.NewGuid(),
            request.ItemId,
            request.Quantity,
            request.Note,
            userName,
            key.Value);

        var response = await gateway.ProposeAsync(worldId, command, cancellationToken);
        EnsureSucceeded(response);
        return response.Purchase
            ?? throw new DomainException(DomainErrorCode.Conflict, "Proposal did not return a purchase.");
    }

    public async Task<PurchaseView> ConfirmAsync(
        string worldId,
        Guid purchaseId,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var userName = session.RequireUserName();
        var world = await GetWorldAsync(worldId, session, cancellationToken);
        WorldAuthorization.EnsureParticipant(world, session);

        var key = IdempotencyKey.Parse(idempotencyKey);
        var command = new ConfirmCommand(purchaseId, userName, key.Value);
        var response = await gateway.ConfirmAsync(worldId, command, cancellationToken);
        EnsureSucceeded(response);
        return response.Purchase
            ?? throw new DomainException(DomainErrorCode.Conflict, "Confirmation did not return a purchase.");
    }

    public async Task<TView> GetChapterAsync<TView>(
        string chapterId,
        SessionContext session,
        CancellationToken cancellationToken)
        where TView : class
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        var response = await gateway.GetChapterAsync<TView>(
            chapterId,
            new GetChapterQuery(membership.UserName, membership.ParticipantId),
            cancellationToken);
        EnsureSucceeded(response);
        return response.Chapter
            ?? throw new DomainException(DomainErrorCode.NotFound, "Chapter projection was not returned.");
    }

    public Task<long> SubmitWishesAsync(
        string chapterId,
        IReadOnlyList<string> selectionIds,
        bool reserveBudget,
        IReadOnlyDictionary<string, WishReason> reasons,
        long expectedVersion,
        long draftVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.SubmitWishesAsync(
                chapterId,
                new SubmitWishesCommand(
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    RequirePositiveVersion(draftVersion, "Wish draft version"),
                    selectionIds.ToArray(),
                    reserveBudget,
                    new Dictionary<string, WishReason>(reasons, StringComparer.Ordinal),
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawWishesAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawWishesAsync(
                chapterId,
                new WithdrawWishesCommand(
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> ProposeChapterPurchaseAsync(
        string chapterId,
        Guid proposalId,
        string itemId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.ProposeChapterPurchaseAsync(
                chapterId,
                new ProposeChapterPurchaseCommand(
                    proposalId,
                    itemId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> ConfirmChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.ConfirmChapterProposalAsync(
                chapterId,
                new ConfirmChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> DeclineChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.DeclineChapterProposalAsync(
                chapterId,
                new DeclineChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawChapterProposalAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawChapterProposalAsync(
                chapterId,
                new WithdrawChapterProposalCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> SuggestChapterAlternativeAsync(
        string chapterId,
        Guid proposalId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.SuggestChapterAlternativeAsync(
                chapterId,
                new SuggestChapterAlternativeCommand(
                    proposalId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> RequestChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.RequestChapterFinishAsync(
                chapterId,
                new RequestChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> AgreeChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.AgreeChapterFinishAsync(
                chapterId,
                new AgreeChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public Task<long> WithdrawChapterFinishAsync(
        string chapterId,
        Guid finishRequestId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteChapterCommandAsync(
            chapterId,
            expectedVersion,
            session,
            idempotencyKey,
            (membership, key) => gateway.WithdrawChapterFinishAsync(
                chapterId,
                new WithdrawChapterFinishCommand(
                    finishRequestId,
                    membership.UserName,
                    membership.ParticipantId,
                    expectedVersion,
                    key),
                cancellationToken),
            cancellationToken);

    public async Task<long> ExitChapterAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Admin access does not grant chapter membership.");
        }

        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        if (membership?.Status == MembershipStatus.Exited)
        {
            WorldAuthorization.RequireChapterIdentityForExitRetry(chapterId, actorUserName, membership);
        }
        else
        {
            WorldAuthorization.RequireActiveChapterMember(chapterId, actorUserName, membership);
        }

        RequireExpectedVersion(expectedVersion);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await gateway.ExitChapterAsync(
            chapterId,
            new ExitChapterCommand(
                membership!.UserName,
                membership.ParticipantId,
                expectedVersion,
                key.Value),
            cancellationToken);
        EnsureSucceeded(response);
        return response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Chapter command did not return a version.");
    }

    /// <summary>
    /// Feature #52: sends one text message through the grain (single durable writer per chapter).
    /// Membership, consent and terminal-contact checks run again inside the grain and the commit.
    /// </summary>
    public async Task<ChapterMessageView> SendChapterMessageAsync(
        string chapterId,
        string? body,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await gateway.SendChapterMessageAsync(
            chapterId,
            new SendChapterMessageCommand(membership.UserName, body ?? string.Empty, key.Value),
            cancellationToken);
        EnsureSucceeded(response);
        var seq = response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Message send did not return a sequence number.");

        // Read the committed row back through the strict read predicate so the caller only ever
        // receives messages its membership authorizes.
        var page = await readModel.ListChapterMessagesAsync(
                chapterId,
                membership.UserName,
                seq - 1,
                1,
                cancellationToken)
            ?? throw new DomainException(DomainErrorCode.Forbidden, "Chapter communication is no longer available.");
        return page.Messages.SingleOrDefault(message => message.Seq == seq)
            ?? throw new DomainException(DomainErrorCode.Conflict, "The sent message could not be read back.");
    }

    /// <summary>Feature #52: server-authoritative history page; null when access is not permitted.</summary>
    public Task<ChapterMessagesView?> ListChapterMessagesAsync(
        string chapterId,
        long afterSeq,
        int take,
        SessionContext session,
        CancellationToken cancellationToken) =>
        readModel.ListChapterMessagesAsync(
            chapterId,
            session.RequireUserName(),
            afterSeq,
            take,
            cancellationToken);

    /// <summary>
    /// Feature #52 block action. Like a terminal exit it prevents all further contact for BOTH
    /// participants, including replays with previously used idempotency keys.
    /// </summary>
    public async Task<long> BlockChapterAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Admin access does not grant chapter membership.");
        }

        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        WorldAuthorization.RequireActiveChapterMember(chapterId, actorUserName, membership);
        RequireExpectedVersion(expectedVersion);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await gateway.BlockChapterAsync(
            chapterId,
            new BlockChapterCommand(membership!.UserName, expectedVersion, key.Value),
            cancellationToken);
        EnsureSucceeded(response);
        return response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Chapter command did not return a version.");
    }

    /// <summary>
    /// Feature #54: optional private post-completion feedback. Membership and consent are checked
    /// here and completion state, contact prevention and the retention window inside the grain.
    /// "Skip" stores nothing; the answer itself is never returned to anyone (FR-301/302).
    /// </summary>
    public async Task<ChapterFeedbackAckView> SubmitChapterFeedbackAsync(
        string chapterId,
        string? choice,
        SessionContext session,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        var normalizedChoice = choice?.Trim().ToLowerInvariant();
        if (normalizedChoice is null ||
            !ChapterFeedbackChoices.All.Contains(normalizedChoice, StringComparer.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Validation, "Unknown feedback choice.");
        }

        var key = IdempotencyKey.Parse(idempotencyKey);
        if (string.Equals(normalizedChoice, ChapterFeedbackChoices.Skip, StringComparison.Ordinal))
        {
            // Skipping is a first-class outcome: no answer row, no event, no penalty (FR-301).
            return new ChapterFeedbackAckView(
                chapterId,
                ChapterFeedbackChoices.Skip,
                ChapterFeedbackAckStates.Skipped,
                null);
        }

        var response = await gateway.SubmitChapterFeedbackAsync(
            chapterId,
            new SubmitChapterFeedbackCommand(
                membership.UserName,
                membership.ParticipantId,
                normalizedChoice,
                key.Value),
            cancellationToken);
        EnsureSucceeded(response);

        return new ChapterFeedbackAckView(
            chapterId,
            response.Choice!,
            response.SupersededPreviousAnswer
                ? ChapterFeedbackAckStates.Changed
                : ChapterFeedbackAckStates.Recorded,
            response.SubmittedAtUtc);
    }

    private async Task<long> ExecuteChapterCommandAsync(
        string chapterId,
        long expectedVersion,
        SessionContext session,
        string? idempotencyKey,
        Func<ChapterMembershipSnapshot, string, Task<ChapterGatewayResponse>> command,
        CancellationToken cancellationToken)
    {
        var membership = await RequireActiveChapterMemberAsync(chapterId, session, cancellationToken);
        RequireExpectedVersion(expectedVersion);
        var key = IdempotencyKey.Parse(idempotencyKey);
        var response = await command(membership, key.Value);
        EnsureSucceeded(response);
        return response.Version
            ?? throw new DomainException(DomainErrorCode.Conflict, "Chapter command did not return a version.");
    }

    private async Task<ChapterMembershipSnapshot> RequireActiveChapterMemberAsync(
        string chapterId,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(
                DomainErrorCode.Forbidden,
                "Admin access does not grant chapter membership.");
        }

        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        return WorldAuthorization.RequireActiveChapterMember(chapterId, actorUserName, membership);
    }

    private static void RequireExpectedVersion(long expectedVersion) =>
        RequirePositiveVersion(expectedVersion, "Expected chapter version");

    private static long RequirePositiveVersion(long version, string name)
    {
        if (version < 1)
        {
            throw new DomainException(DomainErrorCode.Validation, $"{name} must be positive.");
        }

        return version;
    }

    private static void EnsureSucceeded(ChapterGatewayResponse response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "Chapter operation failed.");
    }

    private static void EnsureSucceeded(ChapterFeedbackGatewayResponse response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "Chapter operation failed.");
    }

    private static void EnsureSucceeded<TView>(ChapterQueryResponse<TView> response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "Chapter query failed.");
    }

    private static void EnsureSucceeded(WorldGatewayResponse response)
    {
        if (response.Succeeded)
        {
            return;
        }

        throw new DomainException(
            response.ErrorCode ?? DomainErrorCode.Conflict,
            response.ErrorMessage ?? "World operation failed.");
    }
}

/// <summary>Admin read-only projection service. No admin write operations exist in the approved contract.</summary>
public sealed class AdminService(IWorldReadModel readModel)
{
    public async Task<IReadOnlyList<AdminWorldView>> ListWorldsAsync(
        SessionContext session,
        CancellationToken cancellationToken)
    {
        session.RequireAdmin();
        return await readModel.ListAdminWorldsAsync(cancellationToken);
    }
}

/// <summary>
/// Feature #52 participant reports. Submission is possible for current and former participants
/// (exit/block must never silence an abuse report), is rate-limited per reporter, and never
/// restricts the reported party by itself (FR-108).
/// </summary>
public sealed class ChapterReportService(
    IWorldGateway gateway,
    IWorldReadModel readModel,
    IWorldStateStore store,
    IOptions<ChapterCommunicationOptions> communicationOptions)
{
    public async Task<ChapterReportAckView> FileAsync(
        string chapterId,
        string? reasonCode,
        IReadOnlyList<Guid>? messageIds,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        var actorUserName = session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Admin access does not grant chapter membership.");
        }

        // A reporter must have been a chapter participant; exited and blocked participants stay able
        // to report, which is why the full active/consent gate is deliberately not applied here.
        var membership = await gateway.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
        if (membership is null ||
            !string.Equals(membership.UserName, actorUserName, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(membership.ParticipantId))
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Only a chapter participant can file a report.");
        }

        var reason = reasonCode?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(reason) || !communicationOptions.Value.ReportReasons.Contains(reason, StringComparer.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Validation, "Unknown report reason.");
        }

        var referencedMessages = (messageIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (referencedMessages.Count > communicationOptions.Value.MaxReportMessageReferences)
        {
            throw new DomainException(
                DomainErrorCode.Validation,
                $"A report may reference at most {communicationOptions.Value.MaxReportMessageReferences} messages.");
        }

        // Every referenced message must belong to the reported chapter: a participant can only ever
        // reference messages they were able to see, and no report may create a cross-chapter
        // evidence join. Unknown or foreign ids are rejected with a neutral validation problem.
        if (referencedMessages.Count > 0)
        {
            var chapterMessageIds = await readModel.ListChapterMessageIdsAsync(chapterId, cancellationToken);
            var chapterMessageIdSet = chapterMessageIds.ToHashSet();
            if (!referencedMessages.All(chapterMessageIdSet.Contains))
            {
                throw new DomainException(
                    DomainErrorCode.Validation,
                    "A report may only reference messages of this chapter.");
            }
        }

        var report = new ChapterReportRecord(
            Guid.NewGuid(),
            chapterId,
            membership.UserName,
            membership.ParticipantId,
            reason,
            referencedMessages,
            DateTimeOffset.UtcNow);
        var committed = await store.CommitChapterReportAsync(
            report,
            Math.Max(1, communicationOptions.Value.ReportRateLimit),
            TimeSpan.FromHours(Math.Max(1, communicationOptions.Value.ReportRateLimitWindowHours)),
            cancellationToken);
        if (!committed)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The report rate limit for this participant is exhausted.");
        }

        return new ChapterReportAckView(report.ReportId, "submitted", report.CreatedAtUtc);
    }
}

/// <summary>
/// Feature #52 admin moderation surface: list reports, open evidence, resolve with a decision note.
/// Every method requires the admin role; evidence access and resolution are audited (FR-110).
/// </summary>
public sealed class AdminModerationService(
    IWorldReadModel readModel,
    IWorldStateStore store,
    IOperatorAuditStore auditStore)
{
    public const string EvidenceViewedAction = "chapter-report.evidence-viewed";
    public const string ResolvedAction = "chapter-report.resolved";

    public async Task<IReadOnlyList<AdminChapterReportView>> ListReportsAsync(
        string? status,
        int take,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        session.RequireAdmin();
        return await readModel.ListChapterReportsAsync(status, take, cancellationToken);
    }

    public async Task<AdminReportEvidenceView> OpenEvidenceAsync(
        Guid reportId,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        session.RequireAdmin();
        var evidence = await readModel.GetChapterReportEvidenceAsync(reportId, cancellationToken)
            ?? throw new DomainException(DomainErrorCode.NotFound, "Report not found.");

        // Audited access: ids only - the message bodies delivered by this method are never logged.
        await auditStore.RecordAsync(
            new OperatorAuditEntry(
                Guid.NewGuid(),
                session.RequireUserName(),
                EvidenceViewedAction,
                reportId.ToString(),
                DateTimeOffset.UtcNow),
            cancellationToken);
        return evidence;
    }

    public async Task<AdminChapterReportView> ResolveAsync(
        Guid reportId,
        string? decisionNote,
        SessionContext session,
        CancellationToken cancellationToken)
    {
        session.RequireAdmin();
        var adminUserName = session.RequireUserName();
        if (string.IsNullOrWhiteSpace(decisionNote) || decisionNote.Length > 2000)
        {
            throw new DomainException(DomainErrorCode.Validation, "A decision note of at most 2000 characters is required.");
        }

        var resolved = await store.ResolveChapterReportAsync(
            new ChapterReportResolution(reportId, adminUserName, decisionNote.Trim(), DateTimeOffset.UtcNow),
            cancellationToken);
        if (!resolved)
        {
            throw new DomainException(DomainErrorCode.NotFound, "Report not found.");
        }

        await auditStore.RecordAsync(
            new OperatorAuditEntry(
                Guid.NewGuid(),
                adminUserName,
                ResolvedAction,
                reportId.ToString(),
                DateTimeOffset.UtcNow),
            cancellationToken);

        // Keyed read-back of the resolved report; independent of the list page size.
        return await readModel.GetChapterReportAsync(reportId, cancellationToken)
            ?? throw new DomainException(DomainErrorCode.Conflict, "The resolved report could not be read back.");
    }
}

/// <summary>
/// Resolves a synthetic identity for login. Unknown identities never create a session, and no session
/// is issued unless synthetic authentication is enabled. Admin sessions additionally require the
/// independent synthetic-admin operator switch outside Development.
/// </summary>
public sealed class SyntheticUserService(ISyntheticUserDirectory directory, IOptions<AuthOptions> authOptions)
{
    public async Task<SyntheticUser> RequireAsync(string userName, CancellationToken cancellationToken)
    {
        if (!authOptions.Value.AllowSyntheticAuth)
        {
            // Checked before any lookup so the response never reveals whether an identity exists.
            throw new DomainException(DomainErrorCode.Forbidden, "Synthetic authentication is disabled.");
        }

        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new DomainException(DomainErrorCode.Validation, "User name is required.");
        }

        var user = await directory.FindAsync(userName, cancellationToken)
            ?? throw new DomainException(DomainErrorCode.Unauthorized, "Unknown synthetic user.");

        if (user.IsAdmin && !authOptions.Value.AllowSyntheticAdminAuth)
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Synthetic admin authentication is disabled.");
        }

        return user;
    }
}
