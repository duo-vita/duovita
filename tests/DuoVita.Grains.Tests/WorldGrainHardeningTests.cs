using System.Globalization;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Regression tests for the stale grain cache (BLOCKER-2), the reminder leak (HIGH-2) and actor/request
/// scoped idempotency (security M4, HIGH-3). A concurrent durable writer is simulated by changing the
/// world row directly in the database, which is exactly what a racing grain activation looks like.
/// </summary>
public sealed class WorldGrainHardeningTests : IClassFixture<OrleansFixture>
{
    private const string WorldId = "demo-world-1";

    private readonly OrleansFixture _fixture;

    public WorldGrainHardeningTests(OrleansFixture fixture)
    {
        _fixture = fixture;
    }

    private IWorldGrain Grain => _fixture.Cluster.Client.GetGrain<IWorldGrain>(WorldId);

    [Fact]
    public async Task ReadsAndWrites_ReflectDurableStateAfterAnExternalWriterCommitted()
    {
        // Activate the grain so it caches a snapshot, then change the durable row behind its back.
        var cached = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        await _fixture.ExecuteAsync(
            "UPDATE \"Worlds\" SET \"Version\" = \"Version\" + 1, \"Budget\" = \"Budget\" + 500 WHERE \"WorldId\" = @world",
            ("world", WorldId));

        var fresh = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        Assert.Equal(cached.Version + 1, fresh.Version);
        Assert.Equal(cached.Budget + 500, fresh.Budget);

        // The next write must use the durable version, not the stale activation snapshot.
        var proposal = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Flowers, 1, null, "alice", $"fresh-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.True(proposal.Succeeded, proposal.ErrorMessage);
        Assert.Equal(cached.Version + 2, proposal.World!.Version);

        var durableVersion = await _fixture.ScalarAsync(
            "SELECT \"Version\" FROM \"Worlds\" WHERE \"WorldId\" = @world",
            ("world", WorldId));
        Assert.Equal((long)(cached.Version + 2), Convert.ToInt64(durableVersion, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Expire_AfterExternalVersionBump_CommitsAndReturnsFreshState()
    {
        var purchaseId = Guid.NewGuid();
        var proposal = await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.BoardGame, 1, null, "alice", $"expire-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.True(proposal.Succeeded, proposal.ErrorMessage);

        // A concurrent writer (for example another activation) bumps the version after the grain cached it.
        await _fixture.ExecuteAsync(
            "UPDATE \"Worlds\" SET \"Version\" = \"Version\" + 1 WHERE \"WorldId\" = @world",
            ("world", WorldId));

        var expiry = await Grain.ExpireAsync(new ExpirePurchaseCommand(purchaseId), CancellationToken.None);

        Assert.True(expiry.Succeeded, expiry.ErrorMessage);
        Assert.Equal(200, expiry.StatusCode);
        Assert.Equal(proposal.World!.Version + 2, expiry.World!.Version);
        Assert.Equal("expired", expiry.Purchase!.Status);

        var durableStatus = await _fixture.ScalarAsync(
            "SELECT \"Status\" FROM \"Purchases\" WHERE \"PurchaseId\" = @id",
            ("id", purchaseId));
        Assert.Equal("expired", durableStatus);

        // The purchase is genuinely finalized now, so the confirmation conflict is legitimate and the
        // state read afterwards is fresh (previously the stale cache reported a finalized purchase
        // while the database still had it proposed).
        var confirmation = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", $"confirm-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.False(confirmation.Succeeded);
        Assert.Equal(409, confirmation.StatusCode);

        var state = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        Assert.Equal(expiry.World!.Version, state.Version);
        Assert.Equal("expired", state.Purchases.Single(purchase => purchase.PurchaseId == purchaseId).Status);
    }

    [Fact]
    public async Task Expire_OfFinalizedPurchase_ReturnsFreshStateWithoutWriting()
    {
        var purchaseId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Flowers, 1, null, "alice", $"final-{Guid.NewGuid():N}"),
            CancellationToken.None);
        var confirmation = await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(purchaseId, "bob", $"final-confirm-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.True(confirmation.Succeeded, confirmation.ErrorMessage);

        var expiry = await Grain.ExpireAsync(new ExpirePurchaseCommand(purchaseId), CancellationToken.None);

        Assert.True(expiry.Succeeded);
        Assert.Equal(200, expiry.StatusCode);
        Assert.Null(expiry.Purchase);
        Assert.Equal(confirmation.World!.Version, expiry.World!.Version);
        Assert.Equal("confirmed", expiry.World!.Purchases.Single(purchase => purchase.PurchaseId == purchaseId).Status);
    }

    [Fact]
    public async Task ExpiryReminder_IsReleasedOnConfirmationAndOnExpiry()
    {
        var confirmedId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(confirmedId, Catalog.Groceries, 1, null, "alice", $"reminder-a-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.Equal(1L, await ReminderCountAsync(confirmedId));

        await Grain.ConfirmAsync(
            new ConfirmPurchaseCommand(confirmedId, "bob", $"reminder-a-confirm-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.Equal(0L, await ReminderCountAsync(confirmedId));

        var expiredId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(expiredId, Catalog.Groceries, 1, null, "alice", $"reminder-b-{Guid.NewGuid():N}"),
            CancellationToken.None);
        Assert.Equal(1L, await ReminderCountAsync(expiredId));

        var expiry = await Grain.ExpireAsync(new ExpirePurchaseCommand(expiredId), CancellationToken.None);
        Assert.True(expiry.Succeeded, expiry.ErrorMessage);
        Assert.Equal(0L, await ReminderCountAsync(expiredId));
    }

    [Fact]
    public async Task Propose_SameKeyDifferentRequest_ReturnsConflictInsteadOfReplay()
    {
        var key = $"mismatch-{Guid.NewGuid():N}";
        var first = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Flowers, 1, "one bouquet", "alice", key),
            CancellationToken.None);
        Assert.True(first.Succeeded, first.ErrorMessage);

        var second = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Flowers, 2, "two bouquets", "alice", key),
            CancellationToken.None);

        Assert.False(second.Succeeded);
        Assert.Equal(409, second.StatusCode);
        Assert.Null(second.Purchase);
        var state = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        Assert.Equal(first.World!.Version, state.Version);
        Assert.DoesNotContain(state.Purchases, purchase => purchase.Note == "two bouquets");
    }

    [Fact]
    public async Task Propose_AnotherParticipantsKey_ReturnsConflictWithoutLeakingTheStoredResponse()
    {
        var key = $"actor-{Guid.NewGuid():N}";
        var first = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Flowers, 1, "alice-private-note", "alice", key),
            CancellationToken.None);
        Assert.True(first.Succeeded, first.ErrorMessage);

        var other = await Grain.ProposeAsync(
            new ProposePurchaseCommand(Guid.NewGuid(), Catalog.Flowers, 1, null, "bob", key),
            CancellationToken.None);

        Assert.False(other.Succeeded);
        Assert.Equal(409, other.StatusCode);
        Assert.Null(other.Purchase);
        Assert.DoesNotContain("alice-private-note", other.ErrorMessage ?? string.Empty, StringComparison.Ordinal);
        var state = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        Assert.Equal(first.World!.Version, state.Version);
    }

    [Fact]
    public async Task Confirm_AnotherParticipantsKey_ReturnsConflictInsteadOfReplayingTheirResponse()
    {
        var purchaseId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(purchaseId, Catalog.Flowers, 1, null, "alice", $"confirm-actor-{Guid.NewGuid():N}"),
            CancellationToken.None);
        var key = $"confirm-key-{Guid.NewGuid():N}";
        var bobConfirms = await Grain.ConfirmAsync(new ConfirmPurchaseCommand(purchaseId, "bob", key), CancellationToken.None);
        Assert.True(bobConfirms.Succeeded, bobConfirms.ErrorMessage);

        // alice is the proposer; the same key must never hand her bob's stored confirmation.
        var aliceReusesKey = await Grain.ConfirmAsync(new ConfirmPurchaseCommand(purchaseId, "alice", key), CancellationToken.None);

        Assert.False(aliceReusesKey.Succeeded);
        Assert.Equal(409, aliceReusesKey.StatusCode);
        Assert.Null(aliceReusesKey.Purchase);
    }

    [Fact]
    public async Task Confirm_SameKeyDifferentPurchase_ReturnsConflictInsteadOfReplay()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(firstId, Catalog.Flowers, 1, null, "alice", $"fp-a-{Guid.NewGuid():N}"),
            CancellationToken.None);
        await Grain.ProposeAsync(
            new ProposePurchaseCommand(secondId, Catalog.BoardGame, 1, null, "alice", $"fp-b-{Guid.NewGuid():N}"),
            CancellationToken.None);
        var key = $"fp-confirm-{Guid.NewGuid():N}";
        var first = await Grain.ConfirmAsync(new ConfirmPurchaseCommand(firstId, "bob", key), CancellationToken.None);
        Assert.True(first.Succeeded, first.ErrorMessage);

        var second = await Grain.ConfirmAsync(new ConfirmPurchaseCommand(secondId, "bob", key), CancellationToken.None);

        Assert.False(second.Succeeded);
        Assert.Equal(409, second.StatusCode);
        Assert.Null(second.Purchase);
        var state = (await Grain.GetStateAsync(CancellationToken.None)).World!;
        Assert.Equal("proposed", state.Purchases.Single(purchase => purchase.PurchaseId == secondId).Status);
    }

    private async Task<long> ReminderCountAsync(Guid purchaseId)
    {
        var count = await _fixture.ScalarAsync(
            // Identifiers are unquoted on purpose: the official Orleans script creates the table with
            // unquoted names, which PostgreSQL folds to lower case.
            "SELECT COUNT(*) FROM OrleansRemindersTable WHERE ReminderName = @name",
            ("name", "expire:" + purchaseId));
        return Convert.ToInt64(count, CultureInfo.InvariantCulture);
    }
}
