using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Outbox ordering and reconciliation lookups (code-review mediums): a failed delivery must not let an
/// older event jump behind newer ones, the attempt must be recorded separately from OccurredAtUtc, and
/// the overdue lookup must be bounded and oldest-first.
/// </summary>
public sealed class OutboxStoreTests : IClassFixture<OrleansFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly OrleansFixture _fixture;

    public OutboxStoreTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    private OutboxStore Store => new(CreateContext());

    private DuoVitaDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<DuoVitaDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options);

    [Fact]
    public async Task FailedEvent_KeepsItsPositionAndRecordsTheAttemptSeparately()
    {
        // Tests in this class share one database: drain whatever earlier tests left unpublished so the
        // claims below only ever see this test's two events.
        await _fixture.ExecuteAsync("UPDATE \"OutboxEvents\" SET \"PublishedAtUtc\" = now() WHERE \"PublishedAtUtc\" IS NULL");

        var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);
        var firstPurchase = Guid.NewGuid();
        var secondPurchase = Guid.NewGuid();
        Assert.True((await grain.ProposeAsync(
            new ProposePurchaseCommand(firstPurchase, Catalog.Groceries, 1, null, "alice", $"outbox-a-{Guid.NewGuid():N}"),
            CancellationToken.None)).Succeeded);
        await Task.Delay(TimeSpan.FromMilliseconds(20));
        Assert.True((await grain.ProposeAsync(
            new ProposePurchaseCommand(secondPurchase, Catalog.Groceries, 1, null, "alice", $"outbox-b-{Guid.NewGuid():N}"),
            CancellationToken.None)).Succeeded);

        // Claim strictly in order: the oldest unpublished event comes first.
        var firstBatch = await Store.ClaimAsync(1, 5, TimeSpan.Zero, CancellationToken.None);
        var oldest = Assert.Single(firstBatch);
        Assert.Contains(firstPurchase.ToString(), oldest.PayloadJson, StringComparison.Ordinal);

        var originalOccurredAt = await _fixture.ScalarAsync(
            "SELECT \"OccurredAtUtc\" FROM \"OutboxEvents\" WHERE \"EventId\" = @id",
            ("id", oldest.EventId));

        await Store.MarkFailedAsync(oldest.EventId, "signalr exploded", CancellationToken.None);

        // The failed event stays first in line and keeps OccurredAtUtc; the attempt is tracked apart.
        var afterFailure = await Store.ClaimAsync(10, 5, TimeSpan.Zero, CancellationToken.None);
        Assert.Equal(2, afterFailure.Count);
        Assert.Equal(oldest.EventId, afterFailure[0].EventId);
        Assert.Equal(originalOccurredAt, await _fixture.ScalarAsync(
            "SELECT \"OccurredAtUtc\" FROM \"OutboxEvents\" WHERE \"EventId\" = @id",
            ("id", oldest.EventId)));
        Assert.Equal(1L, Convert.ToInt64(await _fixture.ScalarAsync(
            "SELECT \"Attempts\" FROM \"OutboxEvents\" WHERE \"EventId\" = @id",
            ("id", oldest.EventId)), System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotNull(await _fixture.ScalarAsync(
            "SELECT \"LastAttemptUtc\" FROM \"OutboxEvents\" WHERE \"EventId\" = @id",
            ("id", oldest.EventId)));
        Assert.Equal("signalr exploded", await _fixture.ScalarAsync(
            "SELECT \"LastError\" FROM \"OutboxEvents\" WHERE \"EventId\" = @id",
            ("id", oldest.EventId)));

        // Exhausted events stop being redelivered; published ones disappear from the queue.
        await Store.MarkFailedAsync(oldest.EventId, "again", CancellationToken.None);
        var exhausted = await Store.ClaimAsync(10, 2, TimeSpan.Zero, CancellationToken.None);
        Assert.DoesNotContain(exhausted, record => record.EventId == oldest.EventId);
        await Store.MarkPublishedAsync(afterFailure[1].EventId, CancellationToken.None);
        var rest = await Store.ClaimAsync(10, 5, TimeSpan.Zero, CancellationToken.None);
        Assert.DoesNotContain(rest, record => record.EventId == afterFailure[1].EventId);

        await Store.MarkPublishedAsync(oldest.EventId, CancellationToken.None);
    }

    [Fact]
    public async Task LeasedEvent_IsInvisibleToCompetingRelaysUntilTheLeaseExpires()
    {
        await _fixture.ExecuteAsync("UPDATE \"OutboxEvents\" SET \"PublishedAtUtc\" = now() WHERE \"PublishedAtUtc\" IS NULL");
        var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);
        Assert.True((await grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Groceries, 1, null, "alice", $"lease-{Guid.NewGuid():N}"),
            CancellationToken.None)).Succeeded);

        // The API and the worker both run a relay: once one has claimed the event the other must not
        // see it, otherwise the same event is published twice (observed in compose before the lease).
        var lease = TimeSpan.FromMinutes(1);
        var claimed = await Store.ClaimAsync(10, 5, lease, CancellationToken.None);
        var leased = Assert.Single(claimed);
        Assert.Empty(await Store.ClaimAsync(10, 5, lease, CancellationToken.None));
        Assert.Empty(await Store.ClaimAsync(10, 5, TimeSpan.FromSeconds(30), CancellationToken.None));

        // The owning relay died without publishing: once the lease passes the event is redelivered.
        await _fixture.ExecuteAsync(
            "UPDATE \"OutboxEvents\" SET \"LastAttemptUtc\" = now() - interval '2 minutes' WHERE \"EventId\" = @id",
            ("id", leased.EventId));
        var redelivered = await Store.ClaimAsync(10, 5, lease, CancellationToken.None);
        Assert.Equal(leased.EventId, Assert.Single(redelivered).EventId);

        await Store.MarkPublishedAsync(leased.EventId, CancellationToken.None);
        Assert.Empty(await Store.ClaimAsync(10, 5, TimeSpan.Zero, CancellationToken.None));
    }
    [Fact]
    public async Task OverdueLookup_IsBoundedAndOldestFirst()
    {
        var grain = _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);
        var older = Guid.NewGuid();
        var newer = Guid.NewGuid();
        foreach (var purchaseId in new[] { older, newer })
        {
            Assert.True((await grain.ProposeAsync(
                new ProposePurchaseCommand(purchaseId, Catalog.Groceries, 1, null, "alice", $"overdue-{Guid.NewGuid():N}"),
                CancellationToken.None)).Succeeded);
        }

        // Age the two proposals beyond the TTL without touching their relative order.
        await _fixture.ExecuteAsync(
            "UPDATE \"Purchases\" SET \"CreatedAtUtc\" = now() - interval '3 hours' WHERE \"PurchaseId\" = @id",
            ("id", older));
        await _fixture.ExecuteAsync(
            "UPDATE \"Purchases\" SET \"CreatedAtUtc\" = now() - interval '2 hours' WHERE \"PurchaseId\" = @id",
            ("id", newer));

        var store = new ReconciliationStore(CreateContext());
        var one = await store.FindOverdueProposalsAsync(TimeSpan.FromHours(1), 1, CancellationToken.None);
        var oldest = Assert.Single(one);
        Assert.Equal(older, oldest.PurchaseId);
        Assert.Equal(WorldId, oldest.WorldId);

        var two = await store.FindOverdueProposalsAsync(TimeSpan.FromHours(1), 50, CancellationToken.None);
        var ids = two.Select(proposal => proposal.PurchaseId).ToList();
        Assert.Subset(new HashSet<Guid> { older, newer }, ids.ToHashSet());
        Assert.True(ids.IndexOf(older) < ids.IndexOf(newer), "the older proposal must be returned first");

        // Nothing is overdue when the TTL is long enough to cover them.
        Assert.Empty(await store.FindOverdueProposalsAsync(TimeSpan.FromDays(30), 50, CancellationToken.None));
    }
}
