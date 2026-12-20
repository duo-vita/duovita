namespace DuoVita.Domain;

/// <summary>A synthetic shared-purchase catalog item. Prices are integer DV; no real money.</summary>
public sealed record CatalogItem(string ItemId, long Cost, string NameRu, string NameEn);

/// <summary>Static synthetic catalog for the 001 demo slice.</summary>
public static class Catalog
{
    public const string Groceries = "groceries";
    public const string Flowers = "flowers";
    public const string BoardGame = "board-game";

    public static IReadOnlyList<CatalogItem> Items { get; } =
    [
        new(Groceries, 80, "Продукты", "Groceries"),
        new(Flowers, 120, "Цветы", "Flowers"),
        new(BoardGame, 150, "Настольная игра", "Board game"),
    ];

    public static CatalogItem? Find(string itemId) =>
        Items.FirstOrDefault(item => string.Equals(item.ItemId, itemId, StringComparison.Ordinal));
}
