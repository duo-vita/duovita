using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using DuoVita.Worker.Reconciliation;
using Microsoft.Extensions.DependencyInjection;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Overdue reconciliation (code-review medium): the lookup is bounded by the configured batch size,
/// a failed lookup reports failure so the loop backs off, and the back-off grows but is capped.
/// </summary>
public sealed class ReconciliationServiceTests : IClassFixture<OrleansFixture>
{
    private readonly OrleansFixture _fixture;

    public ReconciliationServiceTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Lookup_UsesTheConfiguredBatchSizeAndTtl_AndTheGrainExpiresTheProposal()
    {
        var store = new RecordingStore();
        var service = CreateService(store, batchSize: 7, ttl: TimeSpan.FromMinutes(23));
        var purchaseId = Guid.NewGuid();
        var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>("demo-world-1");
        var proposal = await grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Groceries, 1, null, "alice", $"reconcile-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.True(proposal.Succeeded, proposal.ErrorMessage);
        store.Overdue = [new OverdueProposal("demo-world-1", purchaseId, DateTimeOffset.UtcNow.AddHours(-3))];

        Assert.True(await service.ReconcileAsync(CancellationToken.None));

        var call = Assert.Single(store.Calls);
        Assert.Equal(7, call.Take);
        Assert.Equal(TimeSpan.FromMinutes(23), call.ProposalTtl);

        // The service never writes world rows itself: the grain (the single durable writer) expired it.
        Assert.Equal("expired", (string?)await _fixture.ScalarAsync(
            "SELECT \"Status\" FROM \"Purchases\" WHERE \"PurchaseId\" = @id",
            ("id", purchaseId)));
    }

    [Fact]
    public async Task FailedLookup_ReportsFailureWithoutStoppingTheLoop()
    {
        var store = new RecordingStore { ThrowOnLookup = new InvalidOperationException("database restarting") };
        var service = CreateService(store);

        Assert.False(await service.ReconcileAsync(CancellationToken.None));
        Assert.Single(store.Calls);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 60)]
    [InlineData(2, 120)]
    [InlineData(6, 300)]
    [InlineData(40, 300)]
    public void Backoff_DoublesFromTheIntervalAndIsCapped(int consecutiveFailures, int expectedSeconds)
    {
        var backoff = OverdueReconciliationService.ComputeBackoff(
            consecutiveFailures,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(300));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), backoff);
    }

    [Fact]
    public void Backoff_IsDisabledWhenTheMaximumIsZero()
    {
        Assert.Equal(
            TimeSpan.Zero,
            OverdueReconciliationService.ComputeBackoff(5, TimeSpan.FromSeconds(30), TimeSpan.Zero));
    }

    private OverdueReconciliationService CreateService(
        RecordingStore store,
        int batchSize = 50,
        TimeSpan? ttl = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IReconciliationStore>(store);
        services.AddSingleton(_fixture.Cluster.Client);
        services.AddLogging();
        services.AddOptions<WorldOptions>().Configure(options =>
        {
            options.ReconciliationBatchSize = batchSize;
            options.ProposalTtl = ttl ?? TimeSpan.FromHours(1);
        });
        var provider = services.BuildServiceProvider();
        return new OverdueReconciliationService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            _fixture.Cluster.Client,
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<WorldOptions>>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<OverdueReconciliationService>>());
    }

    private sealed class RecordingStore : IReconciliationStore
    {
        public List<(TimeSpan ProposalTtl, int Take)> Calls { get; } = [];

        public IReadOnlyList<OverdueProposal> Overdue { get; set; } = [];

        public Exception? ThrowOnLookup { get; set; }

        public Task<IReadOnlyList<OverdueProposal>> FindOverdueProposalsAsync(
            TimeSpan proposalTtl,
            int take,
            CancellationToken cancellationToken)
        {
            Calls.Add((proposalTtl, take));
            if (ThrowOnLookup is not null)
            {
                throw ThrowOnLookup;
            }

            return Task.FromResult(Overdue);
        }
    }
}
