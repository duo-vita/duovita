using System.Text.Json;
using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// Read-only projections for world queries. Writes go through the world grain only. Chapter reads
/// are projected for one actor so unrevealed partner wishes never enter the response graph.
/// </summary>
public sealed class WorldReadModel(DuoVitaDbContext dbContext) : IWorldReadModel
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const int MaxHistoryPageSize = 200;

    public async Task<IReadOnlyList<WorldView>> ListWorldsAsync(
        string userName,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .Include(world => world.Inventory)
            .AsQueryable();

        if (isAdmin)
        {
            // Admin keeps the legacy spectator view; chapter membership is never an admin surface.
            query = query.Where(world => world.ScenarioDefinitionId == null);
        }
        else
        {
            // One authorization surface: chapter worlds require the same fully-consented active
            // membership as the chapter read (GetChapterAsync/ListLiveWorldIdsAsync); stale consent
            // or privacy policy must not expose chapter state through the worlds list.
            query = query.Where(world => world.Lifecycle != "ended" && world.Participants.Any(participant =>
                participant.UserName == userName &&
                ((world.ScenarioDefinitionId == null &&
                  (participant.MembershipStatus == null || participant.MembershipStatus == "active")) ||
                 (world.ScenarioDefinitionId != null &&
                  participant.MembershipStatus == "active" &&
                  participant.ActiveConsentVersion == PairInvitationService.ActiveConsentVersion &&
                  participant.PrivacyVersion == PairInvitationService.CurrentPrivacyVersion &&
                  participant.AdultConfirmed == true &&
                  participant.PrivacyAcknowledged == true &&
                  participant.ParticipantId != null &&
                  participant.JoinedAtUtc != null &&
                  participant.ExitedAtUtc == null &&
                  world.ContactPreventedAtUtc == null))));
        }

        var worlds = await query.OrderBy(world => world.WorldId).ToListAsync(cancellationToken);

        return worlds.Select(ToWorldView).ToList();
    }

    public async Task<IReadOnlyList<PurchaseView>> ListPurchasesAsync(
        string worldId,
        CancellationToken cancellationToken)
    {
        var purchases = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.WorldId == worldId && dbContext.Worlds.Any(world =>
                world.WorldId == purchase.WorldId && world.ScenarioDefinitionId == null))
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return purchases.Select(ToPurchaseView).ToList();
    }

    public async Task<IReadOnlyList<AdminWorldView>> ListAdminWorldsAsync(CancellationToken cancellationToken)
    {
        var worlds = await dbContext.Worlds
            .AsNoTracking()
            .Include(world => world.Participants)
            .Where(world => world.ScenarioDefinitionId == null)
            .OrderBy(world => world.WorldId)
            .ToListAsync(cancellationToken);

        var purchases = await LoadPurchasesAsync(worlds.Select(world => world.WorldId).ToList(), cancellationToken);

        return worlds
            .Select(world => new AdminWorldView(
                world.WorldId,
                world.Version,
                world.Budget,
                world.Participants.OrderBy(participant => participant.Order).Select(participant => participant.UserName).ToList(),
                (purchases.GetValueOrDefault(world.WorldId) ?? []).Select(ToPurchaseView).ToList()))
            .ToList();
    }

    public Task<bool> IsLegacyWorldAsync(string worldId, CancellationToken cancellationToken) =>
        dbContext.Worlds.AsNoTracking().AnyAsync(
            world => world.WorldId == worldId && world.ScenarioDefinitionId == null,
            cancellationToken);

    public async Task<IReadOnlyList<string>> ListLiveWorldIdsAsync(
        string actorUserName,
        CancellationToken cancellationToken) => await dbContext.Worlds
        .AsNoTracking()
        .Where(world => world.Lifecycle != "ended" && world.Participants.Any(participant =>
            participant.UserName == actorUserName &&
            ((world.ScenarioDefinitionId == null &&
              (participant.MembershipStatus == null || participant.MembershipStatus == "active")) ||
             (world.ScenarioDefinitionId != null &&
              participant.MembershipStatus == "active" &&
              participant.ActiveConsentVersion == PairInvitationService.ActiveConsentVersion &&
              participant.PrivacyVersion == PairInvitationService.CurrentPrivacyVersion &&
              participant.AdultConfirmed == true &&
              participant.PrivacyAcknowledged == true &&
              participant.ParticipantId != null &&
              participant.JoinedAtUtc != null &&
              participant.ExitedAtUtc == null &&
              world.ContactPreventedAtUtc == null))))
        .OrderBy(world => world.WorldId)
        .Select(world => world.WorldId)
        .ToListAsync(cancellationToken);

    public async Task<ChapterMembershipSnapshot?> GetChapterMembershipAsync(
        string chapterId,
        string actorUserName,
        CancellationToken cancellationToken)
    {
        var row = await dbContext.Worlds
            .AsNoTracking()
            .Where(world => world.WorldId == chapterId && world.ScenarioDefinitionId != null)
            .SelectMany(world => world.Participants
                .Where(participant => participant.UserName == actorUserName)
                .Select(participant => new
                {
                    Participant = participant,
                    HasExitedMember = world.Participants.Any(candidate =>
                        candidate.MembershipStatus == "exited"),
                }))
            .SingleOrDefaultAsync(cancellationToken);
        var membership = row?.Participant;

        if (membership?.ParticipantId is null ||
            membership.MembershipStatus is null ||
            (row!.HasExitedMember &&
             !string.Equals(membership.MembershipStatus, "exited", StringComparison.Ordinal)))
        {
            return null;
        }
        return new ChapterMembershipSnapshot(
            membership.WorldId,
            membership.UserName,
            membership.ParticipantId,
            membership.Order,
            Enum.Parse<MembershipStatus>(membership.MembershipStatus, ignoreCase: true),
            membership.ActiveConsentVersion,
            ConsentIsCurrent: string.Equals(
                membership.ActiveConsentVersion,
                PairInvitationService.ActiveConsentVersion,
                StringComparison.Ordinal) && string.Equals(
                membership.PrivacyVersion,
                PairInvitationService.CurrentPrivacyVersion,
                StringComparison.Ordinal),
            AdultConfirmed: membership.AdultConfirmed == true,
            PrivacyAcknowledged: membership.PrivacyAcknowledged == true,
            membership.JoinedAtUtc,
            membership.ExitedAtUtc);
    }

    public async Task<ChapterReadView?> GetChapterAsync(
        string chapterId,
        string actorUserName,
        CancellationToken cancellationToken)
    {
        var world = await dbContext.Worlds
            .AsNoTracking()
            .Include(chapter => chapter.Participants)
            .Include(chapter => chapter.Inventory)
            .Include(chapter => chapter.Wishes)
            .Include(chapter => chapter.FinishRequest)
            .Include(chapter => chapter.Keepsake)
            .SingleOrDefaultAsync(chapter =>
                chapter.WorldId == chapterId && chapter.ScenarioDefinitionId != null,
                cancellationToken);

        if (world is null || string.Equals(world.Lifecycle, "ended", StringComparison.Ordinal))
        {
            return null;
        }

        // Terminal-contact prevention (exit or block) hides the chapter from both former participants.
        if (world.ContactPreventedAtUtc is not null)
        {
            return null;
        }

        var participants = world.Participants.OrderBy(participant => participant.Order).ToList();
        var actor = participants.SingleOrDefault(participant =>
            string.Equals(participant.UserName, actorUserName, StringComparison.Ordinal));
        if (!IsActiveMembership(actor))
        {
            return null;
        }

        var partner = participants.SingleOrDefault(participant => participant.UserName != actor!.UserName);
        var partnerWish = partner?.ParticipantId is null
            ? null
            : world.Wishes.SingleOrDefault(wish => wish.ParticipantId == partner.ParticipantId);
        var actorWish = actor!.ParticipantId is null
            ? null
            : world.Wishes.SingleOrDefault(wish => wish.ParticipantId == actor.ParticipantId);
        var wishesRevealed = world.Wishes.Count == 2 &&
            world.Wishes.All(wish => string.Equals(wish.Status, "revealed", StringComparison.Ordinal));
        var ended = string.Equals(world.Lifecycle, "ended", StringComparison.Ordinal);
        var proposals = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => purchase.WorldId == chapterId && purchase.ExpectedWorldVersion != null)
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ThenBy(purchase => purchase.PurchaseId)
            .Select(purchase => ToChapterProposalReadView(purchase))
            .ToListAsync(cancellationToken);

        return new ChapterReadView(
            world.WorldId,
            world.Version,
            Required(world.ScenarioDefinitionId, nameof(world.ScenarioDefinitionId)),
            Required(world.ScenarioDefinitionVersion, nameof(world.ScenarioDefinitionVersion)),
            Required(world.ScenarioSnapshotHash, nameof(world.ScenarioSnapshotHash)),
            Required(world.ScenarioSnapshotJson, nameof(world.ScenarioSnapshotJson)),
            Required(world.Lifecycle, nameof(world.Lifecycle)),
            world.Budget,
            world.Currency,
            world.CreatedAtUtc,
            world.CompletedAtUtc,
            world.EndedAtUtc,
            new ChapterActorReadView(
                actor.UserName,
                Required(actor.ParticipantId, nameof(actor.ParticipantId)),
                actorWish is null ? null : ToWishReadView(actorWish)),
            ended || partner is null
                ? null
                : new ChapterPartnerReadView(
                    partner.UserName,
                    Required(partner.ParticipantId, nameof(partner.ParticipantId)),
                    partnerWish?.Status,
                    partnerWish is not null && partnerWish.Status is "submitted" or "revealed"),
            participants.Select(participant => new ChapterParticipantReadView(
                    participant.UserName,
                    Required(participant.ParticipantId, nameof(participant.ParticipantId)),
                    new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn),
                    participant.Order))
                .ToList(),
            world.Inventory
                .OrderBy(item => item.ItemId)
                .Select(item => new InventoryItemView(item.ItemId, item.Quantity))
                .ToList(),
            wishesRevealed && !ended
                ? world.Wishes.OrderBy(wish => wish.ParticipantId).Select(ToWishReadView).ToList()
                : [],
            proposals,
            ended || world.FinishRequest is null ? null : ToFinishReadView(world.FinishRequest),
            ended ? null : ToKeepsakeReadView(world.Keepsake));
    }

    public async Task<PairInvitationReadView?> GetInvitationAsync(
        Guid invitationId,
        string actorUserName,
        CancellationToken cancellationToken) => ToInvitationReadView(await dbContext.SyntheticPairInvitations
        .AsNoTracking()
        .SingleOrDefaultAsync(invitation =>
            invitation.InvitationId == invitationId &&
            (invitation.InviterUserName == actorUserName || invitation.InviteeUserName == actorUserName),
            cancellationToken));

    public async Task<PairInvitationReadView?> FindInvitationByTokenHashAsync(
        string tokenHash,
        string actorUserName,
        CancellationToken cancellationToken) => ToInvitationReadView(await dbContext.SyntheticPairInvitations
        .AsNoTracking()
        .SingleOrDefaultAsync(invitation =>
            invitation.TokenHash == tokenHash && invitation.InviteeUserName == actorUserName,
            cancellationToken));

    public async Task<IReadOnlyList<PairInvitationReadView>> ListInvitationsAsync(
        string actorUserName,
        CancellationToken cancellationToken) => await dbContext.SyntheticPairInvitations
        .AsNoTracking()
        .Where(invitation =>
            invitation.InviterUserName == actorUserName || invitation.InviteeUserName == actorUserName)
        .OrderByDescending(invitation => invitation.CreatedAtUtc)
        .Select(invitation => new PairInvitationReadView(
            invitation.InvitationId,
            invitation.InviterUserName,
            invitation.InviteeUserName,
            invitation.Status,
            invitation.ScenarioDefinitionId,
            invitation.ScenarioDefinitionVersion,
            invitation.ExpiresAtUtc,
            invitation.CreatedAtUtc,
            invitation.ResolvedAtUtc,
            invitation.CreatedWorldId))
        .ToListAsync(cancellationToken);

    /// <summary>
    /// Feature #52 message history. One query applies the same strict predicate as the chapter read
    /// (active membership, current consent/privacy, acknowledgements, no exit) plus terminal-contact
    /// prevention, so outsiders, stale-consent members, exited and blocked participants all receive
    /// the same definitive null (403 parity).
    /// </summary>
    public async Task<ChapterMessagesView?> ListChapterMessagesAsync(
        string chapterId,
        string actorUserName,
        long afterSeq,
        int take,
        CancellationToken cancellationToken)
    {
        var permitted = await dbContext.Worlds
            .AsNoTracking()
            .Where(world => world.WorldId == chapterId &&
                            world.ScenarioDefinitionId != null &&
                            world.Lifecycle != "ended" &&
                            world.ContactPreventedAtUtc == null &&
                            world.Participants.Any(participant =>
                                participant.UserName == actorUserName &&
                                participant.MembershipStatus == "active" &&
                                participant.ActiveConsentVersion == PairInvitationService.ActiveConsentVersion &&
                                participant.PrivacyVersion == PairInvitationService.CurrentPrivacyVersion &&
                                participant.AdultConfirmed == true &&
                                participant.PrivacyAcknowledged == true &&
                                participant.ParticipantId != null &&
                                participant.JoinedAtUtc != null &&
                                participant.ExitedAtUtc == null))
            .AnyAsync(cancellationToken);
        if (!permitted)
        {
            return null;
        }

        var latestSeq = await dbContext.ChapterMessages
            .Where(message => message.WorldId == chapterId)
            .Select(message => (long?)message.Seq)
            .MaxAsync(cancellationToken) ?? 0;
        var messages = await dbContext.ChapterMessages
            .AsNoTracking()
            .Where(message => message.WorldId == chapterId && message.Seq > afterSeq)
            .OrderBy(message => message.Seq)
            .Take(Math.Clamp(take, 1, MaxHistoryPageSize))
            .Select(message => new ChapterMessageView(
                message.MessageId,
                message.WorldId,
                message.Seq,
                message.SenderUserName,
                message.SenderParticipantId,
                message.Body,
                message.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new ChapterMessagesView(chapterId, latestSeq, messages);
    }

    /// <summary>Admin report list: minimal fields only, never message content (FR-109, FR-110).</summary>
    public async Task<IReadOnlyList<AdminChapterReportView>> ListChapterReportsAsync(
        string? status,
        int take,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ChapterReports.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(report => report.Status == status);
        }

        var reports = await query
            .OrderByDescending(report => report.CreatedAtUtc)
            .ThenByDescending(report => report.ReportId)
            .Take(Math.Clamp(take, 1, MaxHistoryPageSize))
            .ToListAsync(cancellationToken);

        var referencedIds = reports
            .SelectMany(ToReportMessageIds)
            .Distinct()
            .ToList();
        // Defense in depth: a message counts as retained for a report only when it still exists in
        // that report's OWN chapter. Stale or foreign ids can never render another chapter's content.
        var retainedKeys = referencedIds.Count == 0
            ? []
            : (await dbContext.ChapterMessages
                .AsNoTracking()
                .Where(message => referencedIds.Contains(message.MessageId))
                .Select(message => new { message.MessageId, message.WorldId })
                .ToListAsync(cancellationToken))
            .Select(row => (row.WorldId, row.MessageId))
            .ToHashSet();

        return reports
            .Select(report => new AdminChapterReportView(
                report.ReportId,
                report.WorldId,
                report.ReporterUserName,
                report.ReporterParticipantId,
                report.ReasonCode,
                ToReportMessageIds(report),
                report.Status,
                report.DecisionNote,
                report.CreatedAtUtc,
                report.ResolvedAtUtc,
                ContentRetained: ToReportMessageIds(report)
                    .All(id => retainedKeys.Contains((report.WorldId, id)))))
            .ToList();
    }

    public async Task<AdminChapterReportView?> GetChapterReportAsync(
        Guid reportId,
        CancellationToken cancellationToken)
    {
        var report = await dbContext.ChapterReports
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.ReportId == reportId, cancellationToken);
        return report is null
            ? null
            : (await MapChapterReportsAsync([report], cancellationToken)).Single();
    }

    /// <summary>
    /// Maps report rows to their admin views: the retained-evidence join is scoped to each report's
    /// OWN chapter, so stored records with stale or foreign ids never render foreign content.
    /// </summary>
    private async Task<IReadOnlyList<AdminChapterReportView>> MapChapterReportsAsync(
        List<ChapterReportEntity> reports,
        CancellationToken cancellationToken)
    {
        var referencedIds = reports
            .SelectMany(ToReportMessageIds)
            .Distinct()
            .ToList();
        var retainedKeys = referencedIds.Count == 0
            ? []
            : (await dbContext.ChapterMessages
                .AsNoTracking()
                .Where(message => referencedIds.Contains(message.MessageId))
                .Select(message => new { message.MessageId, message.WorldId })
                .ToListAsync(cancellationToken))
            .Select(row => (row.WorldId, row.MessageId))
            .ToHashSet();

        return reports
            .Select(report => new AdminChapterReportView(
                report.ReportId,
                report.WorldId,
                report.ReporterUserName,
                report.ReporterParticipantId,
                report.ReasonCode,
                ToReportMessageIds(report),
                report.Status,
                report.DecisionNote,
                report.CreatedAtUtc,
                report.ResolvedAtUtc,
                ContentRetained: ToReportMessageIds(report)
                    .All(id => retainedKeys.Contains((report.WorldId, id)))))
            .ToList();
    }

    /// <summary>
    /// Audited evidence for one report: referenced message content plus the minimal record. When any
    /// referenced message is no longer retained (retention or chapter deletion), ContentRemoved
    /// marks the record instead of leaving dangling references.
    /// </summary>
    public async Task<AdminReportEvidenceView?> GetChapterReportEvidenceAsync(
        Guid reportId,
        CancellationToken cancellationToken)
    {
        var report = await dbContext.ChapterReports
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.ReportId == reportId, cancellationToken);
        if (report is null)
        {
            return null;
        }

        var referencedIds = ToReportMessageIds(report);
        // Defense in depth: never render content stored under another chapter's id, even if a stale
        // or foreign report record references it - such references surface as ContentRemoved.
        var messages = referencedIds.Count == 0
            ? []
            : await dbContext.ChapterMessages
                .AsNoTracking()
                .Where(message => referencedIds.Contains(message.MessageId) &&
                                  message.WorldId == report.WorldId)
                .OrderBy(message => message.Seq)
                .Select(message => new ChapterMessageView(
                    message.MessageId,
                    message.WorldId,
                    message.Seq,
                    message.SenderUserName,
                    message.SenderParticipantId,
                    message.Body,
                    message.CreatedAtUtc))
                .ToListAsync(cancellationToken);

        return new AdminReportEvidenceView(
            report.ReportId,
            report.WorldId,
            report.ReasonCode,
            report.Status,
            report.ReporterUserName,
            report.CreatedAtUtc,
            report.ResolvedAtUtc,
            referencedIds,
            messages,
            ContentRemoved: messages.Count < referencedIds.Count);
    }

    public async Task<IReadOnlyList<Guid>> ListChapterMessageIdsAsync(
        string chapterId,
        CancellationToken cancellationToken) => await dbContext.ChapterMessages
        .AsNoTracking()
        .Where(message => message.WorldId == chapterId)
        .Select(message => message.MessageId)
        .ToListAsync(cancellationToken);

    private static List<Guid> ToReportMessageIds(ChapterReportEntity report) =>
        JsonSerializer.Deserialize<List<Guid>>(report.MessageIdsJson, JsonOptions) ?? [];

    /// <summary>One query for every world in the request, grouped by world and ordered by creation time.</summary>
    private async Task<Dictionary<string, List<PurchaseEntity>>> LoadPurchasesAsync(
        List<string> worldIds,
        CancellationToken cancellationToken)
    {
        if (worldIds.Count == 0)
        {
            return new Dictionary<string, List<PurchaseEntity>>(StringComparer.Ordinal);
        }

        var rows = await dbContext.Purchases
            .AsNoTracking()
            .Where(purchase => worldIds.Contains(purchase.WorldId))
            .OrderBy(purchase => purchase.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(purchase => purchase.WorldId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
    }

    private static bool IsActiveMembership(WorldParticipantEntity? participant) =>
        participant is not null &&
        string.Equals(participant.MembershipStatus, "active", StringComparison.Ordinal) &&
        participant.AdultConfirmed == true &&
        participant.PrivacyAcknowledged == true &&
        string.Equals(
            participant.ActiveConsentVersion,
            PairInvitationService.ActiveConsentVersion,
            StringComparison.Ordinal) &&
        string.Equals(
            participant.PrivacyVersion,
            PairInvitationService.CurrentPrivacyVersion,
            StringComparison.Ordinal) &&
        participant.ParticipantId is not null &&
        participant.JoinedAtUtc is not null &&
        participant.ExitedAtUtc is null;

    private static ChapterWishReadView ToWishReadView(WorldWishEntity wish)
    {
        var selections = JsonSerializer.Deserialize<List<string>>(wish.SelectionIdsJson, JsonOptions) ?? [];
        var reasons = JsonSerializer.Deserialize<Dictionary<string, string>>(wish.ReasonsJson, JsonOptions)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return new ChapterWishReadView(
            wish.ParticipantId,
            selections,
            wish.ReserveBudget,
            reasons,
            wish.Status,
            wish.DraftVersion,
            wish.SubmittedAtUtc,
            wish.RevealedAtUtc);
    }

    private static ChapterProposalReadView ToChapterProposalReadView(PurchaseEntity purchase) => new(
        purchase.PurchaseId,
        purchase.ItemId,
        purchase.Quantity,
        purchase.UnitCost,
        purchase.TotalCost,
        purchase.ProposedBy,
        Required(purchase.ExpectedWorldVersion, nameof(purchase.ExpectedWorldVersion)),
        purchase.Status,
        purchase.ResolvedBy,
        purchase.CreatedAtUtc,
        purchase.ResolvedAtUtc);

    private static ChapterFinishReadView ToFinishReadView(ChapterFinishRequestEntity finish) => new(
        finish.FinishRequestId,
        finish.RecapVersion,
        finish.RecapHash,
        finish.RequestedByParticipantId,
        finish.SecondAgreedByParticipantId,
        finish.Status,
        finish.RequestedAtUtc,
        finish.ResolvedAtUtc);

    private static ChapterKeepsakeReadView? ToKeepsakeReadView(ChapterKeepsakeEntity? keepsake) => keepsake is null
        ? null
        : new ChapterKeepsakeReadView(
            keepsake.KeepsakeId,
            keepsake.FinalVersion,
            keepsake.FinalStateHash,
            keepsake.Balance,
            JsonSerializer.Deserialize<Dictionary<string, int>>(keepsake.InventorySnapshotJson, JsonOptions)
                ?? new Dictionary<string, int>(StringComparer.Ordinal),
            new LocalizedName(keepsake.TitleRu, keepsake.TitleEn),
            keepsake.ThumbnailReference,
            keepsake.CreatedAtUtc);

    private static PairInvitationReadView? ToInvitationReadView(SyntheticPairInvitationEntity? invitation) => invitation is null
        ? null
        : new PairInvitationReadView(
            invitation.InvitationId,
            invitation.InviterUserName,
            invitation.InviteeUserName,
            invitation.Status,
            invitation.ScenarioDefinitionId,
            invitation.ScenarioDefinitionVersion,
            invitation.ExpiresAtUtc,
            invitation.CreatedAtUtc,
            invitation.ResolvedAtUtc,
            invitation.CreatedWorldId);

    private static T Required<T>(T? value, string propertyName) where T : struct =>
        value ?? throw new InvalidDataException($"Chapter {propertyName} is required.");

    private static string Required(string? value, string propertyName) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidDataException($"Chapter {propertyName} is required.")
            : value;

    private static WorldView ToWorldView(WorldEntity world) => new(
        world.WorldId,
        world.Version,
        world.Budget,
        world.Currency,
        world.Participants
            .OrderBy(participant => participant.Order)
            .Select(participant => new ParticipantView(
                participant.UserName,
                new LocalizedName(participant.DisplayNameRu, participant.DisplayNameEn)))
            .ToList(),
        world.Inventory
            .OrderBy(item => item.ItemId)
            .Select(item => new InventoryItemView(item.ItemId, item.Quantity))
            .ToList(),
        world.CreatedAtUtc,
        world.ScenarioDefinitionId);

    private static PurchaseView ToPurchaseView(PurchaseEntity purchase) => new(
        purchase.PurchaseId,
        purchase.WorldId,
        purchase.ItemId,
        purchase.Quantity,
        purchase.UnitCost,
        purchase.TotalCost,
        purchase.Status,
        purchase.ProposedBy,
        purchase.ConfirmedBy,
        purchase.Note,
        purchase.CreatedAtUtc,
        purchase.ConfirmedAtUtc,
        purchase.Version);
}
