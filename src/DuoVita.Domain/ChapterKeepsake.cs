using System.Collections.ObjectModel;

namespace DuoVita.Domain;

/// <summary>One private immutable snapshot of a completed first-home chapter.</summary>
public sealed class ChapterKeepsake
{
		private ChapterKeepsake(
				Guid keepsakeId,
				string worldId,
				long finalVersion,
				string finalStateHash,
				long balance,
				IReadOnlyDictionary<string, int> inventory,
				LocalizedScenarioText title,
				string thumbnailReference,
				DateTimeOffset createdAtUtc)
		{
				if (keepsakeId == Guid.Empty)
				{
						throw new DomainException(DomainErrorCode.Validation, "Keepsake id is required.");
				}

				if (finalVersion < 1)
				{
						throw new DomainException(DomainErrorCode.Validation, "Keepsake final version must be positive.");
				}

				if (balance < 0)
				{
						throw new DomainException(DomainErrorCode.Validation, "Keepsake balance cannot be negative.");
				}

				var copiedInventory = new Dictionary<string, int>(StringComparer.Ordinal);
				foreach (var (itemId, quantity) in inventory ?? throw new DomainException(DomainErrorCode.Validation, "Keepsake inventory is required."))
				{
						DomainValue.RequireText(itemId, nameof(itemId), ScenarioCatalogItem.MaxIdLength);
						if (quantity != 1)
						{
								throw new DomainException(DomainErrorCode.Validation, "First-home keepsake inventory permits exactly one copy of each item.");
						}

						if (!copiedInventory.TryAdd(itemId, quantity))
						{
								throw new DomainException(DomainErrorCode.Validation, "Keepsake inventory cannot contain duplicate items.");
						}
				}

				KeepsakeId = keepsakeId;
				WorldId = DomainValue.RequireText(worldId, nameof(worldId), World.MaxWorldIdLength);
				FinalVersion = finalVersion;
				FinalStateHash = DomainValue.RequireHash(finalStateHash, nameof(finalStateHash));
				Balance = balance;
				Inventory = new ReadOnlyDictionary<string, int>(copiedInventory);
				Title = title ?? throw new DomainException(DomainErrorCode.Validation, "Keepsake title is required.");
				ThumbnailReference = DomainValue.RequireText(thumbnailReference, nameof(thumbnailReference), 512);
				CreatedAtUtc = createdAtUtc;
		}

		public Guid KeepsakeId { get; }
		public string WorldId { get; }
		public long FinalVersion { get; }
		public string FinalStateHash { get; }
		public long Balance { get; }
		public IReadOnlyDictionary<string, int> Inventory { get; }
		public LocalizedScenarioText Title { get; }
		public string ThumbnailReference { get; }
		public DateTimeOffset CreatedAtUtc { get; }

		public static ChapterKeepsake Create(
				Guid keepsakeId,
				string worldId,
				long finalVersion,
				string finalStateHash,
				long balance,
				IReadOnlyDictionary<string, int> inventory,
				LocalizedScenarioText title,
				string thumbnailReference,
				DateTimeOffset createdAtUtc) =>
				new(
						keepsakeId,
						worldId,
						finalVersion,
						finalStateHash,
						balance,
						inventory,
						title,
						thumbnailReference,
						createdAtUtc);
}
