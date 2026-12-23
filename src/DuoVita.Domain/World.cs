using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DuoVita.Domain;

/// <summary>One quantity-one purchase decision owned by a Feature 002 chapter.</summary>
public sealed class ChapterProposal
{
    internal ChapterProposal(
        Guid proposalId,
        string worldId,
        string itemId,
        int quantity,
        long unitPrice,
        long totalCost,
        string proposedBy,
        long expectedWorldVersion,
        ProposalStatus status,
        string? resolvedBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? resolvedAtUtc)
    {
        ProposalId = proposalId;
        WorldId = worldId;
        ItemId = itemId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        TotalCost = totalCost;
        ProposedBy = proposedBy;
        ExpectedWorldVersion = expectedWorldVersion;
        Status = status;
        ResolvedBy = resolvedBy;
        CreatedAtUtc = createdAtUtc;
        ResolvedAtUtc = resolvedAtUtc;
    }

    public Guid ProposalId { get; }
    public string WorldId { get; }
    public string ItemId { get; }
    public int Quantity { get; }
    public long UnitPrice { get; }
    public long TotalCost { get; }
    public string ProposedBy { get; }
    public long ExpectedWorldVersion { get; }
    public ProposalStatus Status { get; internal set; }
    public string? ResolvedBy { get; internal set; }
    public DateTimeOffset CreatedAtUtc { get; }
    public DateTimeOffset? ResolvedAtUtc { get; internal set; }
    public bool IsPending => Status == ProposalStatus.Pending;

    public static ChapterProposal Restore(
        Guid proposalId,
        string worldId,
        string itemId,
        int quantity,
        long unitPrice,
        long totalCost,
        string proposedBy,
        long expectedWorldVersion,
        ProposalStatus status,
        string? resolvedBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? resolvedAtUtc) => new(
        proposalId,
        worldId,
        itemId,
        quantity,
        unitPrice,
        totalCost,
        proposedBy,
        expectedWorldVersion,
        status,
        resolvedBy,
        createdAtUtc,
        resolvedAtUtc);
}

/// <summary>
/// Shared world aggregate. It is the single source of truth for budget, inventory and purchase state.
/// The aggregate is framework independent; persistence happens through the application store port.
/// </summary>
public sealed class World
{
    public const string DefaultCurrency = "DV";
    public const int MinParticipants = 2;
    public const int MaxParticipants = 2;
    public const int MaxQuantity = 10;
    public const int MaxNoteLength = 280;
    public const int MaxWorldIdLength = 64;

    private readonly List<Purchase> _purchases = [];
    private readonly Dictionary<string, int> _inventory = new(StringComparer.Ordinal);
    private readonly List<WorldMembership> _memberships = [];
    private readonly Dictionary<string, WishSubmission> _wishes = new(StringComparer.Ordinal);
    private readonly List<ChapterProposal> _chapterProposals = [];

    private World(
        string worldId,
        long version,
        long budget,
        string currency,
        DateTimeOffset createdAtUtc,
        IReadOnlyList<Participant> participants)
    {
        WorldId = worldId;
        Version = version;
        Budget = budget;
        Currency = currency;
        CreatedAtUtc = createdAtUtc;
        Participants = participants;
    }

    public string WorldId { get; }
    public long Version { get; private set; }
    public long Budget { get; private set; }
    public string Currency { get; }
    public DateTimeOffset CreatedAtUtc { get; }
    public IReadOnlyList<Participant> Participants { get; }
    public IReadOnlyDictionary<string, int> Inventory => _inventory;
    public IReadOnlyList<Purchase> Purchases => _purchases;
    public bool IsChapter => Scenario is not null;
    public ScenarioSnapshot? Scenario { get; private set; }
    public ScenarioSnapshot? ScenarioSnapshot => Scenario;
    public ChapterLifecycle? Lifecycle { get; private set; }
    public IReadOnlyList<WorldMembership> Memberships => _memberships;
    public IReadOnlyDictionary<string, WishSubmission> Wishes => _wishes;
    public IReadOnlyList<ChapterProposal> ChapterProposals => _chapterProposals;
    public ChapterProposal? PendingChapterProposal => _chapterProposals.SingleOrDefault(proposal => proposal.IsPending);
    public ChapterProposal? PendingProposal => PendingChapterProposal;
    public FinishRequest? FinishRequest { get; private set; }
    public ChapterKeepsake? Keepsake { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? EndedAtUtc { get; private set; }
    public string? EndedByParticipantId { get; private set; }

    /// <summary>
    /// Terminal-contact prevention flag (#52): set by a terminal exit and by the block action. Once
    /// set, every chapter read/write/subscription path must reject both former participants.
    /// </summary>
    public DateTimeOffset? ContactPreventedUtc { get; private set; }

    public static World Create(
        string worldId,
        IReadOnlyList<Participant> participants,
        long budget,
        DateTimeOffset createdAtUtc,
        string currency = DefaultCurrency)
    {
        ValidateIdentity(worldId, participants);
        if (budget < 0)
        {
            throw new DomainException(DomainErrorCode.Validation, "Budget cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Length is < 2 or > 3)
        {
            throw new DomainException(DomainErrorCode.Validation, "Currency must be a two- or three-letter code.");
        }

        return new World(worldId, 1, budget, currency, createdAtUtc, participants);
    }

    /// <summary>Creates an isolated versioned chapter with exactly two active membership snapshots.</summary>
    public static World CreateChapter(
        string worldId,
        ScenarioSnapshot scenario,
        IReadOnlyList<WorldMembership> memberships,
        DateTimeOffset createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ValidateChapterMemberships(memberships);

        var participants = memberships
            .OrderBy(membership => membership.Order)
            .Select(membership => new Participant(
                membership.UserName,
                membership.DisplayNameRu,
                membership.DisplayNameEn))
            .ToArray();
        ValidateIdentity(worldId, participants);

        var world = new World(
            worldId,
            1,
            scenario.StartingBalance,
            scenario.Currency,
            createdAtUtc,
            participants)
        {
            Scenario = scenario,
            Lifecycle = ChapterLifecycle.Arrival,
        };
        world._memberships.AddRange(memberships);
        return world;
    }

    /// <summary>Rebuilds the aggregate from durable state without raising domain events.</summary>
    public static World Restore(
        string worldId,
        long version,
        long budget,
        string currency,
        DateTimeOffset createdAtUtc,
        IReadOnlyList<Participant> participants,
        IReadOnlyDictionary<string, int> inventory,
        IEnumerable<Purchase> purchases)
    {
        ValidateIdentity(worldId, participants);
        if (version < 1)
        {
            throw new DomainException(DomainErrorCode.Validation, "World version must be positive.");
        }

        if (budget < 0)
        {
            throw new DomainException(DomainErrorCode.Validation, "Budget cannot be negative.");
        }

        var world = new World(worldId, version, budget, currency, createdAtUtc, participants);
        foreach (var (itemId, quantity) in inventory)
        {
            if (quantity < 0)
            {
                throw new DomainException(DomainErrorCode.Validation, "Inventory quantity cannot be negative.");
            }

            world._inventory[itemId] = quantity;
        }

        foreach (var purchase in purchases)
        {
            if (purchase.WorldId != worldId)
            {
                throw new DomainException(DomainErrorCode.Validation, "Purchase belongs to a different world.");
            }

            world._purchases.Add(purchase);
        }

        return world;
    }

    /// <summary>Rebuilds all chapter-owned durable state for the single-writer aggregate.</summary>
    public static World RestoreChapter(
        string worldId,
        long version,
        long budget,
        string currency,
        DateTimeOffset createdAtUtc,
        ScenarioSnapshot scenario,
        ChapterLifecycle lifecycle,
        IReadOnlyList<WorldMembership> memberships,
        IReadOnlyDictionary<string, int> inventory,
        IEnumerable<Purchase> purchases,
        IEnumerable<WishSubmission> wishes,
        IEnumerable<ChapterProposal> chapterProposals,
        FinishRequest? finishRequest,
        ChapterKeepsake? keepsake,
        DateTimeOffset? completedAtUtc,
        DateTimeOffset? endedAtUtc,
        string? endedByParticipantId,
        DateTimeOffset? contactPreventedUtc = null)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ValidateChapterMemberships(memberships, allowExited: true);
        var participants = memberships
            .OrderBy(membership => membership.Order)
            .Select(membership => new Participant(
                membership.UserName,
                membership.DisplayNameRu,
                membership.DisplayNameEn))
            .ToArray();
        var world = Restore(worldId, version, budget, currency, createdAtUtc, participants, inventory, purchases);
        world.Scenario = scenario;
        world.Lifecycle = lifecycle;
        world._memberships.AddRange(memberships);

        foreach (var wish in wishes ?? throw new DomainException(DomainErrorCode.Validation, "Chapter wishes are required."))
        {
            if (!world._memberships.Any(member => member.ParticipantId == wish.ParticipantId))
            {
                throw new DomainException(DomainErrorCode.Validation, "Wish belongs to a different chapter participant.");
            }

            if (!world._wishes.TryAdd(wish.ParticipantId, wish))
            {
                throw new DomainException(DomainErrorCode.Validation, "Only one wish state is allowed per participant.");
            }
        }

        foreach (var proposal in chapterProposals ?? throw new DomainException(DomainErrorCode.Validation, "Chapter proposals are required."))
        {
            if (proposal.WorldId != worldId || proposal.Quantity != scenario.ProposalQuantity)
            {
                throw new DomainException(DomainErrorCode.Validation, "Chapter proposal is incompatible with this world.");
            }

            if (world._chapterProposals.Any(existing => existing.ProposalId == proposal.ProposalId))
            {
                throw new DomainException(DomainErrorCode.Validation, "Chapter proposal ids must be unique.");
            }

            world._chapterProposals.Add(proposal);
        }

        if (world._chapterProposals.Count(proposal => proposal.IsPending) > scenario.MaxPendingProposals)
        {
            throw new DomainException(DomainErrorCode.Validation, "A chapter can have only one pending proposal.");
        }

        world.FinishRequest = finishRequest;
        world.Keepsake = keepsake;
        world.CompletedAtUtc = completedAtUtc;
        world.EndedAtUtc = endedAtUtc;
        world.EndedByParticipantId = endedByParticipantId;
        world.ContactPreventedUtc = contactPreventedUtc;
        world.ValidateRestoredChapterState();
        return world;
    }

    public bool IsParticipant(string userName) =>
        Participants.Any(participant => string.Equals(participant.UserName, userName, StringComparison.Ordinal));

    /// <summary>Proposes a purchase. Proposal never debits the shared budget.</summary>
    public Purchase Propose(
        Guid purchaseId,
        string itemId,
        int quantity,
        string? note,
        string proposedBy,
        DateTimeOffset now)
    {
        if (IsChapter)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Use the chapter proposal API for scenario worlds.");
        }

        EnsureParticipant(proposedBy);
        if (purchaseId == Guid.Empty)
        {
            throw new DomainException(DomainErrorCode.Validation, "Purchase id is required.");
        }

        var item = Catalog.Find(itemId)
            ?? throw new DomainException(DomainErrorCode.Validation, "Unknown catalog item.");
        if (quantity is < 1 or > MaxQuantity)
        {
            throw new DomainException(DomainErrorCode.Validation, $"Quantity must be between 1 and {MaxQuantity}.");
        }

        if (note?.Length > MaxNoteLength)
        {
            throw new DomainException(DomainErrorCode.Validation, $"Note cannot exceed {MaxNoteLength} characters.");
        }

        if (_purchases.Any(purchase => purchase.PurchaseId == purchaseId))
        {
            throw new DomainException(DomainErrorCode.Conflict, "A purchase with this id already exists.");
        }

        var totalCost = checked(item.Cost * quantity);
        var purchase = new Purchase(
            purchaseId,
            WorldId,
            itemId,
            quantity,
            item.Cost,
            totalCost,
            PurchaseStatus.Proposed,
            proposedBy,
            null,
            note,
            now,
            null,
            1);

        _purchases.Add(purchase);
        Version = checked(Version + 1);
        return purchase;
    }

    /// <summary>
    /// Confirms a proposal by the other participant. Debits exactly once, updates inventory and
    /// bumps the world version. The proposer can never confirm their own proposal.
    /// </summary>
    public Purchase Confirm(Guid purchaseId, string confirmedBy, DateTimeOffset now)
    {
        if (IsChapter)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Use the chapter confirmation API for scenario worlds.");
        }

        EnsureParticipant(confirmedBy);
        var purchase = FindPurchase(purchaseId)
            ?? throw new DomainException(DomainErrorCode.NotFound, "Purchase not found.");

        if (purchase.Status != PurchaseStatus.Proposed)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Purchase is already finalized.");
        }

        if (string.Equals(purchase.ProposedBy, confirmedBy, StringComparison.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The proposing participant cannot confirm the purchase.");
        }

        if (Budget < purchase.TotalCost)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Insufficient shared budget.");
        }

        purchase.Status = PurchaseStatus.Confirmed;
        purchase.ConfirmedBy = confirmedBy;
        purchase.ConfirmedAtUtc = now;
        purchase.Version = checked(purchase.Version + 1);

        Budget -= purchase.TotalCost;
        _inventory[purchase.ItemId] = _inventory.GetValueOrDefault(purchase.ItemId) + purchase.Quantity;
        Version = checked(Version + 1);

        if (Budget < 0)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Budget cannot become negative.");
        }

        return purchase;
    }

    /// <summary>Moves an arrived chapter into the explicit wish-selection beat.</summary>
    public void BeginChapterWishes(string actor, long expectedWorldVersion, DateTimeOffset now)
    {
        EnsureChapterActor(actor, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Arrival);
        Lifecycle = ChapterLifecycle.Wishes;
        BumpVersion();
    }

    public WishSubmission SubmitChapterWishes(
        string actor,
        IEnumerable<string> selectionIds,
        bool reserveBudget,
        IReadOnlyDictionary<string, WishReason> reasons,
        long draftVersion,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var membership = EnsureChapterActor(actor, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Arrival, ChapterLifecycle.Wishes);
        EnsureNoPendingChapterProposal();
        var draft = WishSubmission.CreateDraft(
            membership.ParticipantId,
            selectionIds,
            reserveBudget,
            reasons,
            draftVersion);
        return SubmitChapterWishes(actor, draft, expectedWorldVersion, now);
    }

    public WishSubmission SubmitChapterWishes(
        string actor,
        WishSubmission draft,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var membership = EnsureChapterActor(actor, expectedWorldVersion);
        ArgumentNullException.ThrowIfNull(draft);
        EnsureChapterLifecycle(ChapterLifecycle.Arrival, ChapterLifecycle.Wishes);
        EnsureNoPendingChapterProposal();
        if (draft.Status != WishSubmissionStatus.Draft || draft.ParticipantId != membership.ParticipantId)
        {
            throw new DomainException(DomainErrorCode.Validation, "Wish draft must belong to the acting participant.");
        }

        ValidateWishItems(draft);
        if (_wishes.TryGetValue(membership.ParticipantId, out var current))
        {
            if (current.Status == WishSubmissionStatus.Revealed)
            {
                throw new DomainException(DomainErrorCode.Conflict, "Revealed wishes are immutable.");
            }

            if (draft.DraftVersion <= current.DraftVersion)
            {
                throw new DomainException(DomainErrorCode.Conflict, "Wish draft version is stale.");
            }
        }

        var submitted = draft.Submit(now);
        _wishes[membership.ParticipantId] = submitted;
        Lifecycle = ChapterLifecycle.Wishes;

        if (_wishes.Count == Memberships.Count &&
            _wishes.Values.All(wish => wish.Status == WishSubmissionStatus.Submitted))
        {
            foreach (var participantWish in _wishes.Values.ToArray())
            {
                _wishes[participantWish.ParticipantId] = participantWish.Reveal(now);
            }

            Lifecycle = ChapterLifecycle.Decisions;
        }

        InvalidatePendingFinish(now);
        BumpVersion();
        return _wishes[membership.ParticipantId];
    }

    public WishSubmission WithdrawChapterWishes(string actor, long expectedWorldVersion, DateTimeOffset now)
    {
        var membership = EnsureChapterActor(actor, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Wishes);
        if (!_wishes.TryGetValue(membership.ParticipantId, out var wish))
        {
            throw new DomainException(DomainErrorCode.NotFound, "Wish submission not found.");
        }

        var withdrawn = wish.Withdraw();
        _wishes[membership.ParticipantId] = withdrawn;
        InvalidatePendingFinish(now);
        BumpVersion();
        return withdrawn;
    }

    public ChapterProposal ProposeChapterPurchase(
        Guid proposalId,
        string itemId,
        int quantity,
        long unitPrice,
        string proposedBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var actor = EnsureChapterActor(proposedBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        if (proposalId == Guid.Empty)
        {
            throw new DomainException(DomainErrorCode.Validation, "Proposal id is required.");
        }

        if (PendingChapterProposal is not null)
        {
            throw new DomainException(DomainErrorCode.Conflict, "A chapter can have only one pending proposal.");
        }

        if (_chapterProposals.Any(proposal => proposal.ProposalId == proposalId) ||
            _purchases.Any(purchase => purchase.PurchaseId == proposalId))
        {
            throw new DomainException(DomainErrorCode.Conflict, "A proposal with this id already exists.");
        }

        var item = Scenario!.FindItem(itemId)
            ?? throw new DomainException(DomainErrorCode.Validation, "Unknown scenario item.");
        if (quantity != Scenario.ProposalQuantity)
        {
            throw new DomainException(DomainErrorCode.Validation, "First-home proposals require quantity one.");
        }

        if (unitPrice != item.Price)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Scenario item price is stale.");
        }

        if (_inventory.ContainsKey(itemId))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter already owns this item.");
        }

        var totalCost = checked(unitPrice * quantity);
        if (Budget < totalCost)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Insufficient shared budget.");
        }

        var proposal = new ChapterProposal(
            proposalId,
            WorldId,
            itemId,
            quantity,
            unitPrice,
            totalCost,
            actor.UserName,
            expectedWorldVersion,
            ProposalStatus.Pending,
            null,
            now,
            null);
        _chapterProposals.Add(proposal);
        InvalidatePendingFinish(now);
        BumpVersion();
        return proposal;
    }

    public ChapterProposal ProposeChapterPurchase(
        Guid proposalId,
        string itemId,
        int quantity,
        string proposedBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var item = Scenario?.FindItem(itemId)
            ?? throw new DomainException(DomainErrorCode.Validation, "Unknown scenario item.");
        return ProposeChapterPurchase(
            proposalId, itemId, quantity, item.Price, proposedBy, expectedWorldVersion, now);
    }

    public Purchase ConfirmChapterPurchase(
        Guid proposalId,
        string confirmedBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var actor = EnsureChapterActor(confirmedBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var proposal = RequirePendingChapterProposal(proposalId);
        if (string.Equals(proposal.ProposedBy, actor.UserName, StringComparison.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The proposing participant cannot confirm the proposal.");
        }

        var item = Scenario!.FindItem(proposal.ItemId)
            ?? throw new DomainException(DomainErrorCode.Conflict, "Scenario item is no longer available.");
        if (proposal.UnitPrice != item.Price || proposal.Quantity != Scenario.ProposalQuantity)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The proposal no longer matches the scenario snapshot.");
        }

        if (_inventory.ContainsKey(item.ItemId))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter already owns this item.");
        }

        if (Budget < proposal.TotalCost)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Insufficient shared budget.");
        }

        proposal.Status = ProposalStatus.Confirmed;
        proposal.ResolvedBy = actor.UserName;
        proposal.ResolvedAtUtc = now;

        var purchase = new Purchase(
            proposal.ProposalId,
            WorldId,
            item.ItemId,
            proposal.Quantity,
            proposal.UnitPrice,
            proposal.TotalCost,
            PurchaseStatus.Confirmed,
            proposal.ProposedBy,
            actor.UserName,
            null,
            proposal.CreatedAtUtc,
            now,
            1);
        _purchases.Add(purchase);
        Budget -= proposal.TotalCost;
        _inventory[item.ItemId] = 1;
        InvalidatePendingFinish(now);
        BumpVersion();
        return purchase;
    }

    public ChapterProposal DeclineChapterProposal(
        Guid proposalId,
        string declinedBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var actor = EnsureChapterActor(declinedBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var proposal = RequirePendingChapterProposal(proposalId);
        if (string.Equals(proposal.ProposedBy, actor.UserName, StringComparison.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The proposer cannot decline their own proposal.");
        }

        ResolveChapterProposal(proposal, ProposalStatus.Declined, actor.UserName, now);
        InvalidatePendingFinish(now);
        BumpVersion();
        return proposal;
    }

    public ChapterProposal WithdrawChapterProposal(
        Guid proposalId,
        string withdrawnBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var actor = EnsureChapterActor(withdrawnBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var proposal = RequirePendingChapterProposal(proposalId);
        if (!string.Equals(proposal.ProposedBy, actor.UserName, StringComparison.Ordinal))
        {
            throw new DomainException(DomainErrorCode.Conflict, "Only the proposer can withdraw a proposal.");
        }

        ResolveChapterProposal(proposal, ProposalStatus.Withdrawn, actor.UserName, now);
        InvalidatePendingFinish(now);
        BumpVersion();
        return proposal;
    }

    public ChapterProposal CancelChapterProposal(
        Guid proposalId,
        string cancelledBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var actor = EnsureChapterActor(cancelledBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var proposal = RequirePendingChapterProposal(proposalId);
        ResolveChapterProposal(proposal, ProposalStatus.Cancelled, actor.UserName, now);
        InvalidatePendingFinish(now);
        BumpVersion();
        return proposal;
    }

    public FinishRequest RequestChapterFinish(
        Guid finishRequestId,
        string requestedBy,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        var membership = EnsureChapterActor(requestedBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        if (_wishes.Count != Memberships.Count || _wishes.Values.Any(wish => wish.Status != WishSubmissionStatus.Revealed))
        {
            throw new DomainException(DomainErrorCode.Conflict, "Both wish lists must be revealed before finishing.");
        }

        if (PendingChapterProposal is not null)
        {
            throw new DomainException(DomainErrorCode.Conflict, "A finish request cannot coexist with a pending proposal.");
        }

        if (FinishRequest?.Status == FinishRequestStatus.Pending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "A chapter already has a pending finish request.");
        }

        var (snapshotJson, hash) = BuildRecap(Version);
        var request = DuoVita.Domain.FinishRequest.Create(
            finishRequestId,
            WorldId,
            Version,
            hash,
            membership.ParticipantId,
            snapshotJson,
            now);
        FinishRequest = request;
        BumpVersion();
        return request;
    }

    public ChapterKeepsake AgreeChapterFinish(
        Guid finishRequestId,
        string agreedBy,
        long expectedWorldVersion,
        Guid keepsakeId,
        string thumbnailReference,
        DateTimeOffset now)
    {
        var membership = EnsureChapterActor(agreedBy, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var request = FinishRequest
            ?? throw new DomainException(DomainErrorCode.NotFound, "Finish request not found.");
        if (request.FinishRequestId != finishRequestId || request.Status != FinishRequestStatus.Pending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Finish request is stale or finalized.");
        }

        if (request.RequestedBy == membership.ParticipantId)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The requester cannot supply the second agreement.");
        }

        var (_, currentHash) = BuildRecap(request.RecapVersion);
        if (!request.MatchesRecap(request.RecapVersion, currentHash) || Version != request.RecapVersion + 1)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The requested finish recap is stale.");
        }

        var agreed = request.Agree(membership.ParticipantId, now);
        var finalVersion = checked(Version + 1);
        var finalStateHash = HashText($"{request.RecapHash}|completed|{finalVersion}");
        var keepsake = ChapterKeepsake.Create(
            keepsakeId,
            WorldId,
            finalVersion,
            finalStateHash,
            Budget,
            Inventory,
            Scenario!.Title,
            thumbnailReference,
            now);

        FinishRequest = agreed.Complete();
        Keepsake = keepsake;
        Lifecycle = ChapterLifecycle.Completed;
        CompletedAtUtc = now;
        Version = finalVersion;
        return keepsake;
    }

    public ChapterKeepsake AgreeChapterFinish(
        Guid finishRequestId,
        string agreedBy,
        long expectedWorldVersion,
        DateTimeOffset now) => AgreeChapterFinish(
        finishRequestId,
        agreedBy,
        expectedWorldVersion,
        Guid.NewGuid(),
        $"private://chapters/{WorldId}/keepsake",
        now);

    public FinishRequest WithdrawChapterFinish(
        Guid finishRequestId,
        string actor,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        EnsureChapterActor(actor, expectedWorldVersion);
        EnsureChapterLifecycle(ChapterLifecycle.Decisions);
        var request = FinishRequest
            ?? throw new DomainException(DomainErrorCode.NotFound, "Finish request not found.");
        if (request.FinishRequestId != finishRequestId || request.Status != FinishRequestStatus.Pending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Finish request is stale or finalized.");
        }

        FinishRequest = request.Withdraw(now);
        BumpVersion();
        return FinishRequest;
    }

    public FinishRequest CancelChapterFinish(
        Guid finishRequestId,
        string actor,
        long expectedWorldVersion,
        DateTimeOffset now)
    {
        EnsureChapterActor(actor, expectedWorldVersion);
        var request = FinishRequest
            ?? throw new DomainException(DomainErrorCode.NotFound, "Finish request not found.");
        if (request.FinishRequestId != finishRequestId || request.Status != FinishRequestStatus.Pending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Finish request is stale or finalized.");
        }

        FinishRequest = request.Cancel(now);
        BumpVersion();
        return FinishRequest;
    }

    public void ExitChapter(string actor, long expectedWorldVersion, DateTimeOffset now)
    {
        var membership = EnsureChapterActor(actor, expectedWorldVersion);
        if (Lifecycle is ChapterLifecycle.Completed or ChapterLifecycle.Ended)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter is already terminal.");
        }

        if (PendingChapterProposal is { } pending)
        {
            ResolveChapterProposal(pending, ProposalStatus.Cancelled, membership.UserName, now);
        }

        if (FinishRequest?.Status == FinishRequestStatus.Pending)
        {
            FinishRequest = FinishRequest.Cancel(now);
        }

        var membershipIndex = _memberships.FindIndex(member => member.ParticipantId == membership.ParticipantId);
        _memberships[membershipIndex] = membership.Exit(now);
        EndedAtUtc = now;
        EndedByParticipantId = membership.ParticipantId;
        Lifecycle = ChapterLifecycle.Ended;
        ContactPreventedUtc = now;
        BumpVersion();
    }

    /// <summary>
    /// Block action (#52): terminal for BOTH participants. Like a terminal exit it stops every
    /// send/read/subscription immediately and is non-punishing beyond contact prevention itself.
    /// </summary>
    public void BlockChapter(string actor, long expectedWorldVersion, DateTimeOffset now)
    {
        var membership = EnsureChapterActor(actor, expectedWorldVersion);
        if (ContactPreventedUtc is not null || Lifecycle is ChapterLifecycle.Completed or ChapterLifecycle.Ended)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter's contact is already terminal.");
        }

        if (PendingChapterProposal is { } pending)
        {
            ResolveChapterProposal(pending, ProposalStatus.Cancelled, membership.UserName, now);
        }

        if (FinishRequest?.Status == FinishRequestStatus.Pending)
        {
            FinishRequest = FinishRequest.Cancel(now);
        }

        // The blocker becomes a former participant exactly like in a terminal exit; the partner keeps
        // their membership row but loses every contact path through the terminal-contact flag.
        var membershipIndex = _memberships.FindIndex(member => member.ParticipantId == membership.ParticipantId);
        _memberships[membershipIndex] = membership.Exit(now);
        EndedAtUtc = now;
        EndedByParticipantId = membership.ParticipantId;
        Lifecycle = ChapterLifecycle.Ended;
        ContactPreventedUtc = now;
        BumpVersion();
    }

    /// <summary>True once terminal contact prevention applies (exit or block), for both participants.</summary>
    public bool IsContactPrevented =>
        ContactPreventedUtc is not null || Lifecycle is ChapterLifecycle.Ended;

    // Short aliases keep chapter command naming role-specific without changing 001 overloads.
    public WishSubmission SubmitWishes(string actor, WishSubmission draft, long expectedVersion, DateTimeOffset now) =>
        SubmitChapterWishes(actor, draft, expectedVersion, now);

    public WishSubmission WithdrawWishes(string actor, long expectedVersion, DateTimeOffset now) =>
        WithdrawChapterWishes(actor, expectedVersion, now);

    public ChapterProposal ProposeChapter(
        Guid proposalId,
        string itemId,
        int quantity,
        long unitPrice,
        string actor,
        long expectedVersion,
        DateTimeOffset now) =>
        ProposeChapterPurchase(proposalId, itemId, quantity, unitPrice, actor, expectedVersion, now);

    public ChapterProposal ProposeChapter(
        Guid proposalId,
        string itemId,
        int quantity,
        string actor,
        long expectedVersion,
        DateTimeOffset now) =>
        ProposeChapterPurchase(proposalId, itemId, quantity, actor, expectedVersion, now);

    public Purchase ConfirmChapter(Guid proposalId, string actor, long expectedVersion, DateTimeOffset now) =>
        ConfirmChapterPurchase(proposalId, actor, expectedVersion, now);

    public ChapterProposal Decline(Guid proposalId, string actor, long expectedVersion, DateTimeOffset now) =>
        DeclineChapterProposal(proposalId, actor, expectedVersion, now);

    public ChapterProposal Withdraw(Guid proposalId, string actor, long expectedVersion, DateTimeOffset now) =>
        WithdrawChapterProposal(proposalId, actor, expectedVersion, now);

    public ChapterProposal Cancel(Guid proposalId, string actor, long expectedVersion, DateTimeOffset now) =>
        CancelChapterProposal(proposalId, actor, expectedVersion, now);

    public FinishRequest RequestFinish(Guid requestId, string actor, long expectedVersion, DateTimeOffset now) =>
        RequestChapterFinish(requestId, actor, expectedVersion, now);

    public ChapterKeepsake AgreeFinish(
        Guid requestId,
        string actor,
        long expectedVersion,
        DateTimeOffset now) =>
        AgreeChapterFinish(requestId, actor, expectedVersion, now);

    public FinishRequest WithdrawFinish(Guid requestId, string actor, long expectedVersion, DateTimeOffset now) =>
        WithdrawChapterFinish(requestId, actor, expectedVersion, now);

    public FinishRequest CancelFinish(Guid requestId, string actor, long expectedVersion, DateTimeOffset now) =>
        CancelChapterFinish(requestId, actor, expectedVersion, now);

    public void Exit(string actor, long expectedVersion, DateTimeOffset now) =>
        ExitChapter(actor, expectedVersion, now);

    /// <summary>Expires a stale proposal without debiting. Feature 002 proposals never expire.</summary>
    public Purchase? Expire(Guid purchaseId, DateTimeOffset now)
    {
        if (IsChapter)
        {
            return null;
        }

        var purchase = FindPurchase(purchaseId);
        if (purchase?.Status != PurchaseStatus.Proposed)
        {
            return null;
        }

        purchase.Status = PurchaseStatus.Expired;
        purchase.Version = checked(purchase.Version + 1);
        Version = checked(Version + 1);
        return purchase;
    }

    public Purchase? FindPurchase(Guid purchaseId) =>
        _purchases.FirstOrDefault(purchase => purchase.PurchaseId == purchaseId);

    public ChapterProposal? FindChapterProposal(Guid proposalId) =>
        _chapterProposals.FirstOrDefault(proposal => proposal.ProposalId == proposalId);

    private WorldMembership EnsureChapterActor(string actor, long expectedWorldVersion)
    {
        if (!IsChapter || Scenario is null || Lifecycle is null)
        {
            throw new DomainException(DomainErrorCode.Conflict, "This operation requires a scenario chapter.");
        }

        if (string.IsNullOrWhiteSpace(actor))
        {
            throw new DomainException(DomainErrorCode.Validation, "Chapter actor is required.");
        }

        var membership = _memberships.FirstOrDefault(member =>
            string.Equals(member.UserName, actor, StringComparison.Ordinal) ||
            string.Equals(member.ParticipantId, actor, StringComparison.Ordinal));
        if (membership is null)
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Actor is not a member of this chapter.");
        }

        if (!membership.IsActive || Lifecycle is ChapterLifecycle.Ended or ChapterLifecycle.Completed)
        {
            throw new DomainException(DomainErrorCode.Forbidden, "Actor does not have active chapter membership.");
        }

        if (expectedWorldVersion != Version)
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter version is stale.");
        }

        return membership;
    }

    private void EnsureChapterLifecycle(params ChapterLifecycle[] allowed)
    {
        if (Lifecycle is null || !allowed.Contains(Lifecycle.Value))
        {
            throw new DomainException(DomainErrorCode.Conflict, "The chapter is not in a compatible lifecycle state.");
        }
    }

    private void EnsureNoPendingChapterProposal()
    {
        if (PendingChapterProposal is not null)
        {
            throw new DomainException(DomainErrorCode.Conflict, "A chapter proposal is pending.");
        }
    }

    private ChapterProposal RequirePendingChapterProposal(Guid proposalId)
    {
        var proposal = FindChapterProposal(proposalId)
            ?? throw new DomainException(DomainErrorCode.NotFound, "Chapter proposal not found.");
        if (!proposal.IsPending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Chapter proposal is already finalized.");
        }

        return proposal;
    }

    private static void ResolveChapterProposal(
        ChapterProposal proposal,
        ProposalStatus status,
        string resolvedBy,
        DateTimeOffset now)
    {
        if (!proposal.IsPending || status == ProposalStatus.Pending)
        {
            throw new DomainException(DomainErrorCode.Conflict, "Only a pending proposal can be resolved.");
        }

        proposal.Status = status;
        proposal.ResolvedBy = resolvedBy;
        proposal.ResolvedAtUtc = now;
    }

    private void ValidateWishItems(WishSubmission wish)
    {
        foreach (var itemId in wish.SelectionIds)
        {
            if (Scenario!.FindItem(itemId) is null)
            {
                throw new DomainException(DomainErrorCode.Validation, "Wish references an unknown scenario item.");
            }
        }
    }

    private void InvalidatePendingFinish(DateTimeOffset now)
    {
        if (FinishRequest?.Status == FinishRequestStatus.Pending)
        {
            FinishRequest = FinishRequest.Cancel(now);
        }
    }

    private (string SnapshotJson, string Hash) BuildRecap(long recapVersion)
    {
        var inventory = Inventory
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new { itemId = pair.Key, quantity = pair.Value });
        var wishes = _wishes.Values
            .OrderBy(wish => wish.ParticipantId, StringComparer.Ordinal)
            .Select(wish => new
            {
                participantId = wish.ParticipantId,
                selectionIds = wish.SelectionIds.Order(StringComparer.Ordinal).ToArray(),
                reserveBudget = wish.ReserveBudget,
                reasons = wish.Reasons
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new { itemId = pair.Key, reason = pair.Value.ToString() }),
                status = wish.Status.ToString(),
            });
        var proposals = _chapterProposals
            .OrderBy(proposal => proposal.CreatedAtUtc)
            .ThenBy(proposal => proposal.ProposalId)
            .Select(proposal => new
            {
                proposalId = proposal.ProposalId,
                itemId = proposal.ItemId,
                status = proposal.Status.ToString(),
                totalCost = proposal.TotalCost,
            });
        var recap = new
        {
            worldId = WorldId,
            scenarioId = Scenario!.ScenarioId,
            scenarioVersion = Scenario.Version,
            recapVersion,
            balance = Budget,
            currency = Currency,
            inventory,
            wishes,
            proposals,
        };
        var snapshotJson = JsonSerializer.Serialize(recap);
        return (snapshotJson, HashText(snapshotJson));
    }

    private static string HashText(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private void BumpVersion() => Version = checked(Version + 1);

    private void ValidateRestoredChapterState()
    {
        if (Scenario is null || Lifecycle is null ||
            Currency != Scenario.Currency ||
            _inventory.Any(pair => pair.Value != 1 || Scenario.FindItem(pair.Key) is null) ||
            _purchases.Any(purchase => purchase.WorldId != WorldId || purchase.Status != PurchaseStatus.Confirmed || purchase.Quantity != 1))
        {
            throw new DomainException(DomainErrorCode.Validation, "Restored chapter state is inconsistent.");
        }

        if (FinishRequest is { } finish && finish.WorldId != WorldId)
        {
            throw new DomainException(DomainErrorCode.Validation, "Finish request belongs to a different chapter.");
        }

        foreach (var proposal in _chapterProposals)
        {
            var item = Scenario.FindItem(proposal.ItemId);
            var proposedByMember = _memberships.FirstOrDefault(member =>
                string.Equals(member.UserName, proposal.ProposedBy, StringComparison.Ordinal));
            if (proposal.WorldId != WorldId || proposal.ProposalId == Guid.Empty || item is null ||
                proposal.Quantity != Scenario.ProposalQuantity || proposal.UnitPrice != item.Price ||
                proposal.TotalCost != item.Price || proposal.ExpectedWorldVersion < 1 || proposedByMember is null ||
                !Enum.IsDefined(proposal.Status) ||
                (proposal.IsPending && (proposal.ResolvedAtUtc is not null || proposal.ResolvedBy is not null)) ||
                (!proposal.IsPending && (proposal.ResolvedAtUtc is null || string.IsNullOrWhiteSpace(proposal.ResolvedBy))) ||
                (proposal.Status == ProposalStatus.Confirmed && !_purchases.Any(purchase =>
                    purchase.PurchaseId == proposal.ProposalId)))
            {
                throw new DomainException(DomainErrorCode.Validation, "Restored chapter proposal state is inconsistent.");
            }
        }

        if (_purchases.Any(purchase =>
                Scenario.FindItem(purchase.ItemId) is not { Price: var expectedPrice } ||
                purchase.UnitCost != expectedPrice ||
                purchase.TotalCost != expectedPrice ||
                purchase.Quantity != 1 ||
                purchase.ConfirmedBy is null ||
                purchase.ConfirmedAtUtc is null ||
                _inventory.GetValueOrDefault(purchase.ItemId) != 1) ||
            _inventory.Keys.Any(itemId => !_purchases.Any(purchase => purchase.ItemId == itemId)))
        {
            throw new DomainException(DomainErrorCode.Validation, "Confirmed chapter purchases and inventory are inconsistent.");
        }

        if (Lifecycle != ChapterLifecycle.Ended && _memberships.Any(member => member.Status == MembershipStatus.Exited))
        {
            throw new DomainException(DomainErrorCode.Validation, "Only an ended chapter can contain an exited membership.");
        }

        if (Lifecycle is ChapterLifecycle.Decisions or ChapterLifecycle.Completed &&
            (_wishes.Count != 2 || _wishes.Values.Any(wish => wish.Status != WishSubmissionStatus.Revealed)))
        {
            throw new DomainException(DomainErrorCode.Validation, "Decision and completed chapters require two revealed wish lists.");
        }

        if (Lifecycle != ChapterLifecycle.Completed && CompletedAtUtc is not null)
        {
            throw new DomainException(DomainErrorCode.Validation, "Only a completed chapter can have a completion time.");
        }

        if (Lifecycle != ChapterLifecycle.Ended && EndedAtUtc is not null)
        {
            throw new DomainException(DomainErrorCode.Validation, "Only an ended chapter can have an exit time.");
        }

        if (Lifecycle == ChapterLifecycle.Completed &&
            (Keepsake is null || Keepsake.WorldId != WorldId || CompletedAtUtc is null ||
             Keepsake.FinalVersion != Version || Keepsake.Balance != Budget ||
             !Keepsake.Inventory.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                 .SequenceEqual(Inventory.OrderBy(pair => pair.Key, StringComparer.Ordinal)) ||
             PendingChapterProposal is not null ||
             FinishRequest?.Status != FinishRequestStatus.Completed))
        {
            throw new DomainException(DomainErrorCode.Validation, "A completed chapter requires one keepsake and resolved consent.");
        }

        if (Lifecycle != ChapterLifecycle.Completed && Keepsake is not null)
        {
            throw new DomainException(DomainErrorCode.Validation, "Only a completed chapter can have a keepsake.");
        }

        if (Lifecycle == ChapterLifecycle.Ended &&
            (EndedAtUtc is null || EndedByParticipantId is null ||
             !_memberships.Any(member => member.ParticipantId == EndedByParticipantId && member.Status == MembershipStatus.Exited) ||
             PendingChapterProposal is not null || FinishRequest?.Status == FinishRequestStatus.Pending))
        {
            throw new DomainException(DomainErrorCode.Validation, "An ended chapter must be terminal with no pending work.");
        }
    }

    private static void ValidateChapterMemberships(
        IReadOnlyList<WorldMembership> memberships,
        bool allowExited = false)
    {
        ArgumentNullException.ThrowIfNull(memberships);
        if (memberships.Count != 2 ||
            memberships.Select(member => member.Order).Distinct().Order().SequenceEqual([0, 1]) == false ||
            memberships.Select(member => member.UserName).Distinct(StringComparer.Ordinal).Count() != 2 ||
            memberships.Select(member => member.ParticipantId).Distinct(StringComparer.Ordinal).Count() != 2 ||
            memberships.Any(member => member.Status == MembershipStatus.Invited) ||
            (!allowExited && memberships.Any(member => !member.IsActive)))
        {
            throw new DomainException(DomainErrorCode.Validation, "A chapter requires two distinct ordered membership snapshots.");
        }
    }

    private void EnsureParticipant(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            throw new DomainException(DomainErrorCode.Validation, "User name is required.");
        }

        if (!IsParticipant(userName))
        {
            throw new DomainException(DomainErrorCode.Forbidden, "User is not a participant of this world.");
        }
    }

    private static void ValidateIdentity(string worldId, IReadOnlyList<Participant> participants)
    {
        if (string.IsNullOrWhiteSpace(worldId) || worldId.Length > MaxWorldIdLength)
        {
            throw new DomainException(DomainErrorCode.Validation, $"World id must be 1-{MaxWorldIdLength} characters.");
        }

        if (participants.Count is < MinParticipants or > MaxParticipants)
        {
            throw new DomainException(DomainErrorCode.Validation, "A world must have exactly two participants.");
        }

        if (participants.Any(participant => string.IsNullOrWhiteSpace(participant.UserName)))
        {
            throw new DomainException(DomainErrorCode.Validation, "Participant user names are required.");
        }

        if (participants.Select(participant => participant.UserName).Distinct(StringComparer.Ordinal).Count() != participants.Count)
        {
            throw new DomainException(DomainErrorCode.Validation, "Participants must be distinct.");
        }
    }
}