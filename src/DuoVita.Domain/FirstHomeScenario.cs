using System.Collections.ObjectModel;

namespace DuoVita.Domain;

/// <summary>One localized scenario text pair. Scenario definitions contain presentation data, never user data.</summary>
public sealed record LocalizedScenarioText
{
		public LocalizedScenarioText(string ru, string en)
		{
				Ru = DomainValue.RequireText(ru, nameof(ru), 1000);
				En = DomainValue.RequireText(en, nameof(en), 1000);
		}

		public string Ru { get; }
		public string En { get; }
}

/// <summary>An immutable catalog entry from the approved first-home scenario.</summary>
public sealed class ScenarioCatalogItem
{
		public const int MaxIdLength = 64;

		public ScenarioCatalogItem(
				string itemId,
				long price,
				LocalizedScenarioText name,
				LocalizedScenarioText description,
				string? scenePosition,
				int ordering)
		{
				ItemId = DomainValue.RequireText(itemId, nameof(itemId), MaxIdLength);
				if (price < 0)
				{
						throw new DomainException(DomainErrorCode.Validation, "Scenario item price cannot be negative.");
				}

				Name = name ?? throw new DomainException(DomainErrorCode.Validation, "Scenario item name is required.");
				Description = description ?? throw new DomainException(DomainErrorCode.Validation, "Scenario item description is required.");
				ScenePosition = scenePosition is null
						? null
						: DomainValue.RequireText(scenePosition, nameof(scenePosition), 64);
				if (ordering < 1)
				{
						throw new DomainException(DomainErrorCode.Validation, "Scenario item ordering must be positive.");
				}

				Ordering = ordering;
				Price = price;
		}

		public string ItemId { get; }
		public long Price { get; }
		public LocalizedScenarioText Name { get; }
		public LocalizedScenarioText Description { get; }
		public string? ScenePosition { get; }
		public int Ordering { get; }
}

/// <summary>
/// Validated versioned first-home definition. Its data is copied into a <see cref="ScenarioSnapshot"/>
/// before use by a chapter so later content changes cannot alter active play.
/// </summary>
public sealed class FirstHomeScenario
{
		public const string DefinitionId = "first-home";
		public const int DefinitionVersion = 1;
		public const long InitialBalance = 1000;
		public const string VirtualCurrency = "DV";
		public const int WishLimit = 2;
		public const int PendingProposalLimit = 1;
		public const int RequiredProposalQuantity = 1;
		public const string ReserveItemId = "reserve";

		private static readonly ReadOnlyDictionary<string, long> ApprovedPrices =
				new(new Dictionary<string, long>(StringComparer.Ordinal)
				{
						["bed"] = 350,
						["sofa"] = 300,
						["table-kitchen"] = 200,
						["game-console"] = 400,
						["weekend-trip"] = 450,
				});

		private static readonly ReadOnlyCollection<string> ApprovedReasonCodes = Array.AsReadOnly(
		["comfort", "fun-together", "practical", "i-like-it", "save-for-later"]);

		public FirstHomeScenario(
				string scenarioId,
				int version,
				LocalizedScenarioText title,
				LocalizedScenarioText goal,
				LocalizedScenarioText arrival,
				LocalizedScenarioText completion,
				long startingBalance,
				string currency,
				int maxWishes,
				int maxPendingProposals,
				int proposalQuantity,
				bool proposalsExpire,
				IEnumerable<ScenarioCatalogItem> items,
				ScenarioCatalogItem reserve,
				IEnumerable<string> reasonCodes)
		{
				ScenarioId = DomainValue.RequireText(scenarioId, nameof(scenarioId), 64);
				if (!string.Equals(ScenarioId, DefinitionId, StringComparison.Ordinal) || version != DefinitionVersion)
				{
						throw new DomainException(DomainErrorCode.Validation, "Unsupported first-home scenario identifier or version.");
				}

				if (startingBalance != InitialBalance)
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home version 1 must start with 1,000 virtual coins.");
				}

				if (!string.Equals(currency, VirtualCurrency, StringComparison.Ordinal))
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home version 1 must use the DV currency code.");
				}

				if (maxWishes != WishLimit || maxPendingProposals != PendingProposalLimit || proposalQuantity != RequiredProposalQuantity)
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home limits must be two wishes, one pending proposal and quantity one.");
				}

				if (proposalsExpire)
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home proposals cannot expire automatically.");
				}

				Title = title ?? throw new DomainException(DomainErrorCode.Validation, "Scenario title is required.");
				Goal = goal ?? throw new DomainException(DomainErrorCode.Validation, "Scenario goal is required.");
				Arrival = arrival ?? throw new DomainException(DomainErrorCode.Validation, "Scenario arrival text is required.");
				Completion = completion ?? throw new DomainException(DomainErrorCode.Validation, "Scenario completion text is required.");
				Version = version;
				StartingBalance = startingBalance;
				Currency = currency;
				MaxWishes = maxWishes;
				MaxPendingProposals = maxPendingProposals;
				ProposalQuantity = proposalQuantity;
				ProposalsExpire = false;
				Items = Array.AsReadOnly(DomainValue.CopyAndRequire(items, nameof(items)).ToArray());
				Reserve = reserve ?? throw new DomainException(DomainErrorCode.Validation, "Reserve option is required.");
				ReasonCodes = Array.AsReadOnly(DomainValue.CopyAndRequire(reasonCodes, nameof(reasonCodes)).ToArray());

				ValidateCatalog();
				ValidateReasons();
		}

		public string ScenarioId { get; }
		public int Version { get; }
		public LocalizedScenarioText Title { get; }
		public LocalizedScenarioText Goal { get; }
		public LocalizedScenarioText Arrival { get; }
		public LocalizedScenarioText Completion { get; }
		public long StartingBalance { get; }
		public string Currency { get; }
		public int MaxWishes { get; }
		public int MaxPendingProposals { get; }
		public int ProposalQuantity { get; }
		public bool ProposalsExpire { get; }
		public IReadOnlyList<ScenarioCatalogItem> Items { get; }
		public ScenarioCatalogItem Reserve { get; }
		public IReadOnlyList<string> ReasonCodes { get; }

		public ScenarioSnapshot CreateSnapshot(string definitionHash) => new(this, definitionHash);

		private void ValidateCatalog()
		{
				if (Items.Count != ApprovedPrices.Count)
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home version 1 requires all five purchasable items.");
				}

				if (Items.Select(item => item.ItemId).Distinct(StringComparer.Ordinal).Count() != Items.Count)
				{
						throw new DomainException(DomainErrorCode.Validation, "Scenario item identifiers must be unique.");
				}

				if (Items.Select(item => item.Ordering).Distinct().Count() != Items.Count ||
						Items.Select(item => item.Ordering).Order().SequenceEqual(Enumerable.Range(1, 5)) == false)
				{
						throw new DomainException(DomainErrorCode.Validation, "Scenario item ordering must contain each position from 1 through 5 once.");
				}

				foreach (var item in Items)
				{
						if (!ApprovedPrices.TryGetValue(item.ItemId, out var approvedPrice))
						{
								throw new DomainException(DomainErrorCode.Validation, "Unknown first-home catalog item.");
						}

						if (item.Price != approvedPrice)
						{
								throw new DomainException(DomainErrorCode.Validation, $"First-home item '{item.ItemId}' has an invalid price.");
						}

						if (string.IsNullOrWhiteSpace(item.ScenePosition))
						{
								throw new DomainException(DomainErrorCode.Validation, "Purchasable scenario items require a scene position.");
						}
				}

				if (Items.Select(item => item.ScenePosition).Distinct(StringComparer.Ordinal).Count() != Items.Count)
				{
						throw new DomainException(DomainErrorCode.Validation, "Scenario scene positions must be unique.");
				}

				if (!string.Equals(Reserve.ItemId, ReserveItemId, StringComparison.Ordinal) ||
						Reserve.Price != 0 ||
						Reserve.Ordering != 6 ||
						Reserve.ScenePosition is not null)
				{
						throw new DomainException(DomainErrorCode.Validation, "The reserve option must be zero-price, non-inventory and ordered sixth.");
				}
		}

		private void ValidateReasons()
		{
				if (ReasonCodes.Count != ApprovedReasonCodes.Count ||
						ReasonCodes.Distinct(StringComparer.Ordinal).Count() != ReasonCodes.Count ||
						ReasonCodes.Any(code => !ApprovedReasonCodes.Contains(code, StringComparer.Ordinal)))
				{
						throw new DomainException(DomainErrorCode.Validation, "First-home reason codes must match the approved versioned set.");
				}
		}
}

/// <summary>Immutable chapter-owned copy of an approved scenario definition.</summary>
public sealed class ScenarioSnapshot
{
		internal ScenarioSnapshot(FirstHomeScenario scenario, string definitionHash)
		{
				ArgumentNullException.ThrowIfNull(scenario);
				DefinitionHash = DomainValue.RequireHash(definitionHash, nameof(definitionHash));
				ScenarioId = scenario.ScenarioId;
				Version = scenario.Version;
				Title = scenario.Title;
				Goal = scenario.Goal;
				Arrival = scenario.Arrival;
				Completion = scenario.Completion;
				StartingBalance = scenario.StartingBalance;
				Currency = scenario.Currency;
				MaxWishes = scenario.MaxWishes;
				MaxPendingProposals = scenario.MaxPendingProposals;
				ProposalQuantity = scenario.ProposalQuantity;
				ProposalsExpire = scenario.ProposalsExpire;
				Items = Array.AsReadOnly(scenario.Items.ToArray());
				Reserve = scenario.Reserve;
				ReasonCodes = Array.AsReadOnly(scenario.ReasonCodes.ToArray());
		}

		public string ScenarioId { get; }
		public int Version { get; }
		public string DefinitionHash { get; }
		public LocalizedScenarioText Title { get; }
		public LocalizedScenarioText Goal { get; }
		public LocalizedScenarioText Arrival { get; }
		public LocalizedScenarioText Completion { get; }
		public long StartingBalance { get; }
		public string Currency { get; }
		public int MaxWishes { get; }
		public int MaxPendingProposals { get; }
		public int ProposalQuantity { get; }
		public bool ProposalsExpire { get; }
		public IReadOnlyList<ScenarioCatalogItem> Items { get; }
		public ScenarioCatalogItem Reserve { get; }
		public IReadOnlyList<string> ReasonCodes { get; }

		public ScenarioCatalogItem? FindItem(string itemId) =>
				Items.FirstOrDefault(item => string.Equals(item.ItemId, itemId, StringComparison.Ordinal));
}

internal static class DomainValue
{
		public static string RequireText(string? value, string propertyName, int maxLength)
		{
				if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
				{
						throw new DomainException(
								DomainErrorCode.Validation,
								$"{propertyName} must contain between 1 and {maxLength} characters.");
				}

				return value;
		}

		public static string RequireHash(string? value, string propertyName)
		{
				var text = RequireText(value, propertyName, 64);
				if (text.Length != 64 || !text.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f'))
				{
						throw new DomainException(DomainErrorCode.Validation, $"{propertyName} must be a lowercase SHA-256 hex value.");
				}

				return text;
		}

		public static List<T> CopyAndRequire<T>(IEnumerable<T>? values, string propertyName)
		{
				ArgumentNullException.ThrowIfNull(values, propertyName);
				var copy = values.ToList();
				if (copy.Any(value => value is null))
				{
						throw new DomainException(DomainErrorCode.Validation, $"{propertyName} cannot contain null values.");
				}

				return copy;
		}
}
