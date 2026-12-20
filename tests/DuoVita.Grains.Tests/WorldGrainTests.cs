using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

public sealed class WorldGrainTests : IClassFixture<OrleansFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly OrleansFixture _fixture;

    public WorldGrainTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);

    [Fact]
    public async Task ProposeAndConfirm_DebitExactlyOnce()
    {
        var purchaseId = Guid.NewGuid();

        var initial = await Grain.GetStateAsync(CancellationToken.None);
        var proposal = await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Flowers, 2, "anniversary", "alice", "propose-key-0001"),
            CancellationToken.None);

        Assert.True(proposal.Succeeded);
        Assert.Equal(201, proposal.StatusCode);
        Assert.Equal("proposed", proposal.Purchase!.Status);

        var confirmation = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "confirm-key-0001"),
            CancellationToken.None);

        Assert.True(confirmation.Succeeded);
        Assert.Equal("confirmed", confirmation.Purchase!.Status);
        Assert.Equal(initial.World!.Budget - 240, confirmation.World!.Budget);
        var initialFlowers = initial.World!.Inventory.FirstOrDefault(item => item.ItemId == Catalog.Flowers)?.Quantity ?? 0;
        Assert.Equal(initialFlowers + 2, confirmation.World!.Inventory.Single(item => item.ItemId == Catalog.Flowers).Quantity);
    }

    [Fact]
    public async Task Propose_ByOutsider_ReturnsForbidden()
    {
        var response = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Groceries, 1, null, "mallory", "propose-key-0002"),
            CancellationToken.None);

        Assert.False(response.Succeeded);
        Assert.Equal(403, response.StatusCode);
        Assert.Equal("forbidden", response.ErrorCode);
    }

    [Fact]
    public async Task Confirm_ByProposer_ReturnsConflict()
    {
        var purchaseId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Groceries, 1, null, "alice", "propose-key-0003"),
            CancellationToken.None);

        var response = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "alice", "confirm-key-0002"),
            CancellationToken.None);

        Assert.False(response.Succeeded);
        Assert.Equal(409, response.StatusCode);
        Assert.Equal("conflict", response.ErrorCode);
    }

    [Fact]
    public async Task Confirm_RetryWithSameIdempotencyKey_ReturnsStoredResponse()
    {
        var purchaseId = Guid.NewGuid();
        var initialRetry = await Grain.GetStateAsync(CancellationToken.None);
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.BoardGame, 1, null, "alice", "propose-key-0004"),
            CancellationToken.None);

        var first = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "confirm-key-0003"),
            CancellationToken.None);
        var retry = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "confirm-key-0003"),
            CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.True(retry.Succeeded);
        Assert.Equal(200, retry.StatusCode);
        Assert.Equal(first.Purchase!.PurchaseId, retry.Purchase!.PurchaseId);
        Assert.Equal(initialRetry.World!.Budget - 150, (await Grain.GetStateAsync(CancellationToken.None)).World!.Budget);
    }

    [Fact]
    public async Task ConcurrentConfirmations_DebitExactlyOnce()
    {
        var purchaseId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Flowers, 1, null, "alice", "propose-key-0005"),
            CancellationToken.None);

        var initialConcurrent = await Grain.GetStateAsync(CancellationToken.None);
        var first = Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "confirm-key-0004"),
            CancellationToken.None);
        var second = Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "confirm-key-0005"),
            CancellationToken.None);

        var results = await Task.WhenAll(first, second);

        Assert.Single(results, response => response.Succeeded);
        Assert.Single(results, response => !response.Succeeded && response.ErrorCode == "conflict");
        Assert.Equal(initialConcurrent.World!.Budget - 120, (await Grain.GetStateAsync(CancellationToken.None)).World!.Budget);
    }

    [Fact]
    public async Task Proposal_ExpiresViaReminderAfterTtl()
    {
        var purchaseId = Guid.NewGuid();
        var initial = await Grain.GetStateAsync(CancellationToken.None);
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.BoardGame, 1, null, "alice", "propose-key-0006"),
            CancellationToken.None);

        var deadline = DateTime.UtcNow.AddSeconds(20);
        string? status = null;
        while (DateTime.UtcNow < deadline)
        {
            var state = await Grain.GetStateAsync(CancellationToken.None);
            status = state.World!.Purchases.Single(purchase => purchase.PurchaseId == purchaseId).Status;
            if (status == "expired")
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }

        Assert.Equal("expired", status);
        Assert.Equal(initial.World!.Budget, (await Grain.GetStateAsync(CancellationToken.None)).World!.Budget);
    }

    [Fact]
    public async Task JobState_PersistsAcrossClusterRestart()
    {
        const string jobId = "job-restart-1";
        var job = _fixture.Cluster.Client.GetGrain<IJobGrain>(jobId);
        await job.EnqueueAsync("translation", "{\"text\":\"hello\",\"targetLocale\":\"ru\"}");
        Assert.Equal(JobClaimResult.Claimed, await job.TryClaimAsync());
        Assert.Equal("in-progress", (await job.GetAsync()).Status);

        var restarted = await _fixture.RestartAsync();
        var afterRestart = await restarted.Client.GetGrain<IJobGrain>(jobId).GetAsync();

        Assert.Equal("in-progress", afterRestart.Status);
        Assert.Equal(1, afterRestart.Attempts);
    }
}

public sealed class WorldRestartTests : IClassFixture<OrleansFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly OrleansFixture _fixture;

    public WorldRestartTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task State_SurvivesClusterRestart()
    {
        var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);
        var purchaseId = Guid.NewGuid();
        await grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Flowers, 1, null, "alice", "restart-propose-1"),
            CancellationToken.None);
        await grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", "restart-confirm-1"),
            CancellationToken.None);

        var before = await grain.GetStateAsync(CancellationToken.None);

        var restarted = await _fixture.RestartAsync();
        var after = await restarted.Client.GetGrain<IWorldGrain>(WorldId).GetStateAsync(CancellationToken.None);

        Assert.Equal(before.World!.Budget, after.World!.Budget);
        Assert.Equal(before.World!.Version, after.World!.Version);
        Assert.Equal(
            before.World!.Purchases.Single(purchase => purchase.PurchaseId == purchaseId).Status,
            after.World!.Purchases.Single(purchase => purchase.PurchaseId == purchaseId).Status);
    }
}
