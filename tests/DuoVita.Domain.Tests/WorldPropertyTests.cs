using DuoVita.Domain;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace DuoVita.Domain.Tests;

public sealed class WorldPropertyTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Arbitrary<int> QuantityArb() => Arb.From(Gen.Choose(1, 10));

    private static Arbitrary<int> RetryArb() => Arb.From(Gen.Choose(1, 10));

    private static Arbitrary<string> ParticipantArb() =>
        Arb.From(Gen.Choose(0, 1).Select(index => index == 0 ? "alice" : "bob"));

    private static Arbitrary<string> OutsiderArb() =>
        Arb.From(Gen.Elements("mallory", "admin", "eve"));

    private static World CreateWorld(long budget = 1000) =>
        World.Create(
            "demo-world-1",
            [new Participant("alice", "Алиса", "Alice"), new Participant("bob", "Боб", "Bob")],
            budget,
            Now);

    [Fact]
    public void RetriesAndConcurrentConfirmationsDebitExactlyOnce() =>
        Prop.ForAll(
            QuantityArb(),
            RetryArb(),
            (quantity, attempts) =>
            {
                var budget = 1000 + (150 * quantity);
                var world = CreateWorld(budget);
                var purchase = world.Propose(Guid.NewGuid(), Catalog.BoardGame, quantity, null, "alice", Now);
                var successes = 0;

                for (var attempt = 0; attempt < attempts; attempt++)
                {
                    try
                    {
                        world.Confirm(purchase.PurchaseId, "bob", Now.AddMinutes(attempt + 1));
                        successes++;
                    }
                    catch (DomainException exception) when (exception.Code == DomainErrorCode.Conflict)
                    {
                        // A retry after the single successful confirmation must be rejected.
                    }
                }

                return successes == 1
                    && world.Budget == budget - (150 * quantity)
                    && world.Inventory[Catalog.BoardGame] == quantity
                    && world.Purchases.Single().Status == PurchaseStatus.Confirmed;
            }).QuickCheckThrowOnFailure();

    [Fact]
    public void BudgetIsNeverNegative() =>
        Prop.ForAll(
            QuantityArb(),
            QuantityArb(),
            (quantity, budgetUnits) =>
            {
                var budget = Math.Max(1, budgetUnits) * 100L;
                var world = CreateWorld(budget);
                var purchase = world.Propose(Guid.NewGuid(), Catalog.Groceries, quantity, null, "alice", Now);

                if (budget < purchase.TotalCost)
                {
                    try
                    {
                        world.Confirm(purchase.PurchaseId, "bob", Now);
                        return false;
                    }
                    catch (DomainException exception)
                    {
                        return exception.Code == DomainErrorCode.Conflict && world.Budget >= 0;
                    }
                }

                world.Confirm(purchase.PurchaseId, "bob", Now);
                return world.Budget >= 0 && world.Budget == budget - purchase.TotalCost;
            }).QuickCheckThrowOnFailure();

    [Fact]
    public void ProposerCannotConfirmTheirOwnProposal() =>
        Prop.ForAll(
            ParticipantArb(),
            QuantityArb(),
            (proposer, quantity) =>
            {
                var world = CreateWorld();
                var purchase = world.Propose(Guid.NewGuid(), Catalog.Flowers, quantity, null, proposer, Now);

                try
                {
                    world.Confirm(purchase.PurchaseId, proposer, Now);
                    return false;
                }
                catch (DomainException exception)
                {
                    return exception.Code == DomainErrorCode.Conflict && world.Budget == 1000;
                }
            }).QuickCheckThrowOnFailure();

    [Fact]
    public void ThirdPartyIsRejected() =>
        Prop.ForAll(
            OutsiderArb(),
            QuantityArb(),
            (outsider, quantity) =>
            {
                var world = CreateWorld();

                try
                {
                    world.Propose(Guid.NewGuid(), Catalog.Groceries, quantity, null, outsider, Now);
                    return false;
                }
                catch (DomainException exception) when (exception.Code == DomainErrorCode.Forbidden)
                {
                }

                var purchase = world.Propose(Guid.NewGuid(), Catalog.Groceries, quantity, null, "alice", Now);
                try
                {
                    world.Confirm(purchase.PurchaseId, outsider, Now);
                    return false;
                }
                catch (DomainException exception) when (exception.Code == DomainErrorCode.Forbidden)
                {
                }

                return world.Budget == 1000;
            }).QuickCheckThrowOnFailure();
}