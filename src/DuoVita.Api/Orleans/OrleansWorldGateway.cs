using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using DuoVita.Grains;
using Microsoft.Extensions.DependencyInjection;
using Orleans;

namespace DuoVita.Api.Orleans;

/// <summary>Orleans implementation of the application world gateway.</summary>
public sealed class OrleansWorldGateway(
    IClusterClient clusterClient,
    IServiceScopeFactory serviceScopeFactory) : IWorldGateway
{
    private IWorldGrain GetGrain(string worldId) => clusterClient.GetGrain<IWorldGrain>(worldId);

    public async Task<WorldGatewayResponse> GetAsync(string worldId, CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).GetStateAsync(cancellationToken);
        return Map(response);
    }

    public async Task<WorldGatewayResponse> ProposeAsync(
        string worldId,
        ProposeCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ProposeAsync(
            new ProposePurchaseCommand(
                command.PurchaseId,
                command.ItemId,
                command.Quantity,
                command.Note,
                command.ProposedBy,
                command.IdempotencyKey),
            cancellationToken);

        return Map(response);
    }

    public async Task<WorldGatewayResponse> ConfirmAsync(
        string worldId,
        ConfirmCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ConfirmAsync(
            new ConfirmPurchaseCommand(
                command.PurchaseId,
                command.ConfirmedBy,
                command.IdempotencyKey),
            cancellationToken);

        return Map(response);
    }

    public async Task<WorldGatewayResponse> ExpireAsync(
        string worldId,
        Guid purchaseId,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(worldId).ExpireAsync(
            new ExpirePurchaseCommand(purchaseId),
            cancellationToken);

        return Map(response);
    }

    public async Task<ChapterMembershipSnapshot?> GetChapterMembershipAsync(
        string chapterId,
        string actorUserName,
        CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var readModel = scope.ServiceProvider.GetRequiredService<IWorldReadModel>();
        return await readModel.GetChapterMembershipAsync(chapterId, actorUserName, cancellationToken);
    }

    public async Task<ChapterQueryResponse<TView>> GetChapterAsync<TView>(
        string chapterId,
        GetChapterQuery query,
        CancellationToken cancellationToken)
    {
        if (typeof(TView) != typeof(ChapterReadView))
        {
            return new ChapterQueryResponse<TView>(
                false,
                501,
                null,
                $"The chapter gateway does not support {typeof(TView).Name}.",
                default);
        }

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var readModel = scope.ServiceProvider.GetRequiredService<IWorldReadModel>();
        var membership = await readModel.GetChapterMembershipAsync(
            chapterId,
            query.ActorUserName,
            cancellationToken);
        if (membership is null ||
            !string.Equals(membership.ParticipantId, query.ActorParticipantId, StringComparison.Ordinal))
        {
            return new ChapterQueryResponse<TView>(
                false,
                403,
                DomainErrorCode.Forbidden,
                "Only an active, consenting chapter member may access this chapter.",
                default);
        }

        try
        {
            WorldAuthorization.RequireActiveChapterMember(chapterId, query.ActorUserName, membership);
        }
        catch (DomainException)
        {
            return new ChapterQueryResponse<TView>(
                false,
                403,
                DomainErrorCode.Forbidden,
                "Only an active, consenting chapter member may access this chapter.",
                default);
        }

        var chapter = await readModel.GetChapterAsync(chapterId, query.ActorUserName, cancellationToken);
        if (chapter is null)
        {
            return new ChapterQueryResponse<TView>(
                false,
                404,
                DomainErrorCode.NotFound,
                "Chapter not found.",
                default);
        }

        return new ChapterQueryResponse<TView>(
            true,
            200,
            null,
            null,
            (TView)(object)chapter);
    }

    public async Task<ChapterGatewayResponse> SubmitWishesAsync(
        string chapterId,
        Application.SubmitWishesCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).SubmitWishesAsync(
            new GrainInterfaces.SubmitWishesCommand(
                command.ActorUserName,
                command.SelectionIds.ToList(),
                command.ReserveBudget,
                command.Reasons.ToDictionary(pair => pair.Key, pair => pair.Value.ToString(), StringComparer.Ordinal),
                command.DraftVersion,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> WithdrawWishesAsync(
        string chapterId,
        Application.WithdrawWishesCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).WithdrawWishesAsync(
            new GrainInterfaces.WithdrawWishesCommand(
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> ProposeChapterPurchaseAsync(
        string chapterId,
        Application.ProposeChapterPurchaseCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).ProposeChapterPurchaseAsync(
            new GrainInterfaces.ProposeChapterPurchaseCommand(
                command.ProposalId,
                command.ItemId,
                1,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> ConfirmChapterProposalAsync(
        string chapterId,
        ConfirmChapterProposalCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).ConfirmChapterPurchaseAsync(
            new ConfirmChapterPurchaseCommand(
                command.ProposalId,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> DeclineChapterProposalAsync(
        string chapterId,
        DeclineChapterProposalCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).DeclinePurchaseAsync(
            new DeclinePurchaseCommand(
                command.ProposalId,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> WithdrawChapterProposalAsync(
        string chapterId,
        WithdrawChapterProposalCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).WithdrawPurchaseAsync(
            new WithdrawPurchaseCommand(
                command.ProposalId,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> SuggestChapterAlternativeAsync(
        string chapterId,
        SuggestChapterAlternativeCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).SuggestAlternativeAsync(
            new SuggestAlternativeCommand(
                command.ProposalId,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> RequestChapterFinishAsync(
        string chapterId,
        RequestChapterFinishCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).RequestFinishAsync(
            new RequestFinishCommand(
                command.FinishRequestId,
                command.ActorUserName,
                command.ExpectedVersion,
                string.Empty,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> AgreeChapterFinishAsync(
        string chapterId,
        AgreeChapterFinishCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).AgreeFinishAsync(
            new AgreeFinishCommand(
                command.FinishRequestId,
                command.ActorUserName,
                command.ExpectedVersion,
                string.Empty,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> WithdrawChapterFinishAsync(
        string chapterId,
        WithdrawChapterFinishCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).WithdrawFinishAsync(
            new WithdrawFinishCommand(
                command.FinishRequestId,
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> ExitChapterAsync(
        string chapterId,
        Application.ExitChapterCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).ExitChapterAsync(
            new GrainInterfaces.ExitChapterCommand(
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterGatewayResponse> SendChapterMessageAsync(
        string chapterId,
        Application.SendChapterMessageCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).SendChapterMessageAsync(
            new GrainInterfaces.SendChapterMessageCommand(
                command.ActorUserName,
                command.Body,
                command.IdempotencyKey),
            cancellationToken);
        // Version carries the authoritative message seq for this operation.
        return new ChapterGatewayResponse(
            response.Succeeded,
            response.StatusCode,
            ParseErrorCode(response.ErrorCode),
            response.ErrorMessage,
            response.Seq);
    }

    public async Task<ChapterGatewayResponse> BlockChapterAsync(
        string chapterId,
        Application.BlockChapterCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).BlockChapterAsync(
            new GrainInterfaces.BlockChapterCommand(
                command.ActorUserName,
                command.ExpectedVersion,
                command.IdempotencyKey),
            cancellationToken);
        return MapChapter(response);
    }

    public async Task<ChapterFeedbackGatewayResponse> SubmitChapterFeedbackAsync(
        string chapterId,
        Application.SubmitChapterFeedbackCommand command,
        CancellationToken cancellationToken)
    {
        var response = await GetGrain(chapterId).SubmitChapterFeedbackAsync(
            new GrainInterfaces.SubmitChapterFeedbackCommand(
                command.ActorUserName,
                command.ActorParticipantId,
                command.Choice,
                command.IdempotencyKey),
            cancellationToken);
        return new ChapterFeedbackGatewayResponse(
            response.Succeeded,
            response.StatusCode,
            ParseErrorCode(response.ErrorCode),
            response.ErrorMessage,
            response.FeedbackChoice,
            response.FeedbackSubmittedAtUtcTicks is null
                ? null
                : new DateTimeOffset(response.FeedbackSubmittedAtUtcTicks.Value, TimeSpan.Zero),
            response.FeedbackSupersededPrevious ?? false);
    }

    private static ChapterGatewayResponse MapChapter(WorldGrainResponse response) => new(
        response.Succeeded,
        response.StatusCode,
        ParseErrorCode(response.ErrorCode),
        response.ErrorMessage,
        response.Chapter?.Version);

    private static WorldGatewayResponse Map(WorldGrainResponse response) => new(
        response.Succeeded,
        response.StatusCode,
        ParseErrorCode(response.ErrorCode),
        response.ErrorMessage,
        response.World is null ? null : WorldMapper.ToView(response.World),
        response.Purchase is null ? null : WorldMapper.ToView(response.Purchase));

    private static DomainErrorCode? ParseErrorCode(string? code) => code switch
    {
        "validation" => DomainErrorCode.Validation,
        "unauthorized" => DomainErrorCode.Unauthorized,
        "forbidden" => DomainErrorCode.Forbidden,
        "contact_prevented" => DomainErrorCode.Forbidden,
        "not_found" => DomainErrorCode.NotFound,
        "conflict" => DomainErrorCode.Conflict,
        _ => null,
    };
}
