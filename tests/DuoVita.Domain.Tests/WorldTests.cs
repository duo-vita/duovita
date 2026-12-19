using DuoVita.Domain;
using Xunit;

namespace DuoVita.Domain.Tests;

public sealed class WorldTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static World CreateWorld(long budget = 1000) =>
        World.Create(
            "demo-world-1",
            [new Participant("alice", "Алиса", "Alice"), new Participant("bob", "Боб", "Bob")],
            budget,
            Now);

    [Fact]
    public void Propose_DoesNotDebitBudget_AndBumpsVersion()
    {
        var world = CreateWorld();

        var purchase = world.Propose(Guid.NewGuid(), Catalog.Flowers, 2, "anniversary", "alice", Now);

        Assert.Equal(PurchaseStatus.Proposed, purchase.Status);
        Assert.Equal(240, purchase.TotalCost);
        Assert.Equal(1000, world.Budget);
        Assert.Equal(2, world.Version);
        Assert.Empty(world.Inventory);
    }

    [Fact]
    public void Confirm_ByOtherParticipant_DebitsExactlyOnce()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.BoardGame, 1, null, "alice", Now);

        var confirmed = world.Confirm(purchase.PurchaseId, "bob", Now.AddMinutes(1));

        Assert.Equal(PurchaseStatus.Confirmed, confirmed.Status);
        Assert.Equal("bob", confirmed.ConfirmedBy);
        Assert.Equal(850, world.Budget);
        Assert.Equal(1, world.Inventory[Catalog.BoardGame]);
        Assert.Equal(3, world.Version);
    }

    [Fact]
    public void Confirm_ByProposer_ThrowsConflict()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.Groceries, 1, null, "alice", Now);

        var exception = Assert.Throws<DomainException>(() => world.Confirm(purchase.PurchaseId, "alice", Now));

        Assert.Equal(DomainErrorCode.Conflict, exception.Code);
        Assert.Equal(1000, world.Budget);
    }

    [Fact]
    public void Confirm_ByOutsider_ThrowsForbidden()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.Groceries, 1, null, "alice", Now);

        var exception = Assert.Throws<DomainException>(() => world.Confirm(purchase.PurchaseId, "mallory", Now));

        Assert.Equal(DomainErrorCode.Forbidden, exception.Code);
        Assert.Equal(1000, world.Budget);
    }

    [Fact]
    public void Propose_ByOutsider_ThrowsForbidden()
    {
        var world = CreateWorld();

        var exception = Assert.Throws<DomainException>(
            () => world.Propose(Guid.NewGuid(), Catalog.Groceries, 1, null, "mallory", Now));

        Assert.Equal(DomainErrorCode.Forbidden, exception.Code);
    }

    [Fact]
    public void Confirm_Twice_DebitsOnlyOnce()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.Flowers, 1, null, "alice", Now);

        world.Confirm(purchase.PurchaseId, "bob", Now.AddMinutes(1));
        var exception = Assert.Throws<DomainException>(
            () => world.Confirm(purchase.PurchaseId, "bob", Now.AddMinutes(2)));

        Assert.Equal(DomainErrorCode.Conflict, exception.Code);
        Assert.Equal(880, world.Budget);
        Assert.Equal(1, world.Inventory[Catalog.Flowers]);
    }

    [Fact]
    public void Confirm_WithInsufficientBudget_ThrowsConflict_AndKeepsBudget()
    {
        var world = CreateWorld(budget: 50);
        var purchase = world.Propose(Guid.NewGuid(), Catalog.Groceries, 1, null, "alice", Now);

        var exception = Assert.Throws<DomainException>(() => world.Confirm(purchase.PurchaseId, "bob", Now));

        Assert.Equal(DomainErrorCode.Conflict, exception.Code);
        Assert.Equal(50, world.Budget);
    }

    [Fact]
    public void Expire_DoesNotDebit_AndIsIdempotent()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.BoardGame, 1, null, "alice", Now);

        var expired = world.Expire(purchase.PurchaseId, Now.AddMinutes(30));

        Assert.NotNull(expired);
        Assert.Equal(PurchaseStatus.Expired, expired.Status);
        Assert.Equal(1000, world.Budget);
        Assert.Null(world.Expire(purchase.PurchaseId, Now.AddMinutes(31)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(11)]
    public void Propose_WithInvalidQuantity_ThrowsValidation(int quantity)
    {
        var world = CreateWorld();

        var exception = Assert.Throws<DomainException>(
            () => world.Propose(Guid.NewGuid(), Catalog.Groceries, quantity, null, "alice", Now));

        Assert.Equal(DomainErrorCode.Validation, exception.Code);
    }

    [Fact]
    public void Propose_WithUnknownItem_ThrowsValidation()
    {
        var world = CreateWorld();

        var exception = Assert.Throws<DomainException>(
            () => world.Propose(Guid.NewGuid(), "unknown-item", 1, null, "alice", Now));

        Assert.Equal(DomainErrorCode.Validation, exception.Code);
    }

    [Fact]
    public void Restore_RebuildsTheSameAggregate()
    {
        var world = CreateWorld();
        var purchase = world.Propose(Guid.NewGuid(), Catalog.Flowers, 2, null, "alice", Now);
        world.Confirm(purchase.PurchaseId, "bob", Now.AddMinutes(1));

        var restored = World.Restore(
            world.WorldId,
            world.Version,
            world.Budget,
            world.Currency,
            world.CreatedAtUtc,
            world.Participants,
            world.Inventory,
            world.Purchases);

        Assert.Equal(760, restored.Budget);
        Assert.Equal(2, restored.Inventory[Catalog.Flowers]);
        Assert.Equal(PurchaseStatus.Confirmed, restored.Purchases.Single().Status);
    }

    [Fact]
    public void IdempotencyKey_ParsesAndValidatesBoundaries()
    {
        Assert.Equal("12345678", IdempotencyKey.Parse("12345678").Value);

        Assert.Throws<DomainException>(() => IdempotencyKey.Parse("short"));
        Assert.Throws<DomainException>(() => IdempotencyKey.Parse(new string('x', 129)));
        Assert.Throws<DomainException>(() => IdempotencyKey.Parse(null));
    }
}
