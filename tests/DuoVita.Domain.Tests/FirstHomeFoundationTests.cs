using DuoVita.Domain;
using Xunit;

namespace DuoVita.Domain.Tests;

public sealed class FirstHomeFoundationTests
{
		private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		private static readonly string Hash = new('a', 64);

		[Fact]
		public void Scenario_ValidatesApprovedCatalogAndCreatesImmutableSnapshot()
		{
				var itemSource = CreateItems();
				var scenario = CreateScenario(itemSource);

				var snapshot = scenario.CreateSnapshot(Hash);
				itemSource[0] = Item("bed", 350, "Изменено", "Changed", "changed-position", 1);

				Assert.Equal(FirstHomeScenario.InitialBalance, snapshot.StartingBalance);
				Assert.Equal(5, snapshot.Items.Count);
				Assert.Equal(350, snapshot.FindItem("bed")?.Price);
				Assert.Equal("reserve", snapshot.Reserve.ItemId);
				Assert.IsAssignableFrom<IReadOnlyList<ScenarioCatalogItem>>(snapshot.Items);
		}

		[Fact]
		public void Scenario_RejectsChangedApprovedPriceAndDuplicateOrdering()
		{
				var invalidPrice = CreateItems();
				invalidPrice[0] = new ScenarioCatalogItem(
						"bed", 349, Text("Кровать", "Bed"), Text("Описание", "Description"), "sleeping-area", 1);

				var priceError = Assert.Throws<DomainException>(() => CreateScenario(invalidPrice));
				Assert.Equal(DomainErrorCode.Validation, priceError.Code);

				var duplicateOrder = CreateItems();
				duplicateOrder[1] = new ScenarioCatalogItem(
						"sofa", 300, Text("Диван", "Sofa"), Text("Описание", "Description"), "sitting-area", 1);

				Assert.Throws<DomainException>(() => CreateScenario(duplicateOrder));
		}

		[Fact]
		public void Membership_RequiresActiveConsentAndMaintainsExitTerminalState()
		{
				Assert.Throws<DomainException>(() => WorldMembership.Restore(
						"alice", "participant-alice", "Алиса", "Alice", 0, MembershipStatus.Active,
						"consent-v1", false, true, "privacy-v1", "ru", Now, null));

				var member = ActiveMember();
				var exited = member.Exit(Now.AddMinutes(1));

				Assert.True(member.IsActive);
				Assert.False(exited.IsActive);
				Assert.Equal(MembershipStatus.Exited, exited.Status);
				Assert.Equal(Now.AddMinutes(1), exited.ExitedAtUtc);
		}

		[Fact]
		public void Wishes_EnforceDistinctReserveExclusiveChoicesAndImmutableReveal()
		{
				var reasons = new Dictionary<string, WishReason>(StringComparer.Ordinal)
				{
						["bed"] = WishReason.Comfort,
				};
				var draft = WishSubmission.CreateDraft("participant-alice", ["bed"], false, reasons);
				var submitted = draft.Submit(Now);
				var revealed = submitted.Reveal(Now.AddMinutes(1));

				Assert.Equal(WishSubmissionStatus.Revealed, revealed.Status);
				Assert.Equal(Now, revealed.SubmittedAtUtc);
				Assert.Equal(Now.AddMinutes(1), revealed.RevealedAtUtc);
				Assert.Throws<DomainException>(() => revealed.Submit(Now.AddMinutes(2)));
				Assert.Throws<DomainException>(() => WishSubmission.CreateDraft(
						"participant-alice", ["bed", "bed"], false, reasons));
				Assert.Throws<DomainException>(() => WishSubmission.CreateDraft(
						"participant-alice", ["bed"], true, reasons));
		}

		[Fact]
		public void FinishRequest_RequiresDifferentParticipantAndMatchingRecap()
		{
				var request = FinishRequest.Create(
						Guid.NewGuid(), "world-1", 7, Hash, "participant-alice", "{\"balance\":1000}", Now);

				Assert.True(request.MatchesRecap(7, Hash));
				Assert.False(request.MatchesRecap(8, Hash));
				Assert.Throws<DomainException>(() => request.Agree("participant-alice", Now.AddMinutes(1)));

				var agreed = request.Agree("participant-bob", Now.AddMinutes(1));
				var completed = agreed.Complete();

				Assert.Equal(FinishRequestStatus.Completed, completed.Status);
				Assert.Equal("participant-bob", completed.SecondAgreedBy);
				Assert.Throws<DomainException>(() => completed.Withdraw(Now.AddMinutes(2)));
		}

		[Fact]
		public void Keepsake_CopiesInventoryAndSupportsSavingsOnlyCompletion()
		{
				var inventory = new Dictionary<string, int>(StringComparer.Ordinal);
				var keepsake = ChapterKeepsake.Create(
						Guid.NewGuid(), "world-1", 12, Hash, 1000, inventory,
						Text("Наш первый дом", "Our First Home"), "private://first-home/world-1", Now);
				inventory["bed"] = 1;

				Assert.Equal(1000, keepsake.Balance);
				Assert.Empty(keepsake.Inventory);
				Assert.Equal("Our First Home", keepsake.Title.En);
		}

		private static WorldMembership ActiveMember() => WorldMembership.CreateActive(
				"alice", "participant-alice", "Алиса", "Alice", 0,
				"consent-v1", "privacy-v1", "ru", Now);

		private static LocalizedScenarioText Text(string ru, string en) => new(ru, en);

		private static List<ScenarioCatalogItem> CreateItems() =>
		[
				Item("bed", 350, "Кровать", "Bed", "sleeping-area", 1),
				Item("sofa", 300, "Диван", "Sofa", "sitting-area", 2),
				Item("table-kitchen", 200, "Стол", "Table", "dining-area", 3),
				Item("game-console", 400, "Приставка", "Console", "entertainment-corner", 4),
				Item("weekend-trip", 450, "Поездка", "Trip", "memory-board", 5),
		];

		private static ScenarioCatalogItem Item(
				string id, long price, string nameRu, string nameEn, string position, int ordering) =>
				new(id, price, Text(nameRu, nameEn), Text("Описание", "Description"), position, ordering);

		private static FirstHomeScenario CreateScenario(IEnumerable<ScenarioCatalogItem> items) =>
				new(
						FirstHomeScenario.DefinitionId,
						FirstHomeScenario.DefinitionVersion,
						Text("Наш первый дом", "Our First Home"),
						Text("Обустройте дом", "Make a home"),
						Text("Ключи у вас", "The keys are yours"),
						Text("Дом готов", "The home is ready"),
						1000,
						"DV",
						2,
						1,
						1,
						false,
						items,
						new ScenarioCatalogItem(
								"reserve", 0, Text("В запасе", "In reserve"),
								Text("Сохранить бюджет", "Save the budget"), null, 6),
						["comfort", "fun-together", "practical", "i-like-it", "save-for-later"]);
}
