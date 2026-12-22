using DuoVita.Domain;
using Xunit;

namespace DuoVita.Domain.Tests;

public sealed class ChapterWorldAggregateTests
{
		private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		private static readonly string Hash = new('a', 64);

		[Fact]
		public void CreateChapter_CapturesScenarioAndMembershipSnapshots()
		{
				var world = CreateChapter();

				Assert.True(world.IsChapter);
				Assert.Same(ScenarioSnapshot, world.ScenarioSnapshot);
				Assert.Equal(ChapterLifecycle.Arrival, world.Lifecycle);
				Assert.Equal(1000, world.Budget);
				Assert.Equal("DV", world.Currency);
				Assert.Empty(world.Inventory);
				Assert.Equal(2, world.Memberships.Count);
				Assert.All(world.Memberships, membership => Assert.True(membership.IsActive));
		}

		[Fact]
		public void Wishes_ArePrivateStateUntilBothSubmit_ThenRevealAtomically()
		{
				var world = RevealWishes(out var aliceWish, out var bobWish);

				Assert.Equal(WishSubmissionStatus.Revealed, aliceWish.Status);
				Assert.Equal(WishSubmissionStatus.Revealed, bobWish.Status);
				Assert.Equal(ChapterLifecycle.Decisions, world.Lifecycle);
				Assert.All(world.Wishes.Values, wish => Assert.Equal(WishSubmissionStatus.Revealed, wish.Status));
				Assert.Equal(Now.AddMinutes(1), world.Wishes["participant-bob"].RevealedAtUtc);
				Assert.Equal(1000, world.Budget);
				Assert.Empty(world.Inventory);
		}

		[Fact]
		public void Proposal_RequiresQuantityOneOneCopyOnePendingAndCurrentPrice()
		{
				var world = RevealWishes(out _, out _);
				var version = world.Version;

				var proposal = world.ProposeChapter(
						Guid.NewGuid(), "table-kitchen", 1, 200, "alice", version, Now.AddMinutes(2));

				Assert.Same(proposal, world.PendingProposal);
				Assert.Equal(1000, world.Budget);
				Assert.Empty(world.Inventory);
				Assert.Equal(version + 1, world.Version);
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "sofa", 1, "bob", world.Version, Now.AddMinutes(3)));
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "sofa", 2, "bob", world.Version, Now.AddMinutes(3)));
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "sofa", 1, 299, "bob", world.Version, Now.AddMinutes(3)));
		}

		[Fact]
		public void ConfirmChapterProposal_RevalidatesActorSnapshotBudgetAndInventory()
		{
				var world = RevealWishes(out _, out _);
				var proposal = world.ProposeChapter(
						Guid.NewGuid(), "table-kitchen", 1, 200, "alice", world.Version, Now.AddMinutes(2));

				Assert.Equal(
						DomainErrorCode.Conflict,
						Assert.Throws<DomainException>(() =>
								world.ConfirmChapter(proposal.ProposalId, "alice", world.Version, Now.AddMinutes(3))).Code);

				var purchase = world.ConfirmChapter(proposal.ProposalId, "bob", world.Version, Now.AddMinutes(3));

				Assert.Equal(PurchaseStatus.Confirmed, purchase.Status);
				Assert.Equal(ProposalStatus.Confirmed, proposal.Status);
				Assert.Equal(800, world.Budget);
				Assert.Equal(1, world.Inventory["table-kitchen"]);
				Assert.Single(world.Purchases);
				Assert.Null(world.PendingProposal);
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "table-kitchen", 1, "alice", world.Version, Now.AddMinutes(4)));
				Assert.Throws<DomainException>(() => world.ConfirmChapter(
						proposal.ProposalId, "bob", world.Version, Now.AddMinutes(4)));
				Assert.Null(world.Expire(proposal.ProposalId, Now.AddDays(1)));
		}

		[Fact]
		public void DeclineWithdrawAndCancel_ResolveWithoutDebitAndCannotBeReopened()
		{
				var declineWorld = RevealWishes(out _, out _);
				var declined = declineWorld.ProposeChapter(
						Guid.NewGuid(), "game-console", 1, "bob", declineWorld.Version, Now.AddMinutes(2));
				declineWorld.Decline(declined.ProposalId, "alice", declineWorld.Version, Now.AddMinutes(3));

				Assert.Equal(ProposalStatus.Declined, declined.Status);
				Assert.Equal(1000, declineWorld.Budget);
				Assert.Empty(declineWorld.Inventory);
				Assert.Throws<DomainException>(() => declineWorld.Decline(
						declined.ProposalId, "alice", declineWorld.Version, Now.AddMinutes(4)));

				var withdrawWorld = RevealWishes(out _, out _);
				var withdrawn = withdrawWorld.ProposeChapter(
						Guid.NewGuid(), "sofa", 1, "alice", withdrawWorld.Version, Now.AddMinutes(2));
				withdrawWorld.Withdraw(withdrawn.ProposalId, "alice", withdrawWorld.Version, Now.AddMinutes(3));
				Assert.Equal(ProposalStatus.Withdrawn, withdrawn.Status);

				var cancelWorld = RevealWishes(out _, out _);
				var cancelled = cancelWorld.ProposeChapter(
						Guid.NewGuid(), "bed", 1, "alice", cancelWorld.Version, Now.AddMinutes(2));
				cancelWorld.Cancel(cancelled.ProposalId, "bob", cancelWorld.Version, Now.AddMinutes(3));
				Assert.Equal(ProposalStatus.Cancelled, cancelled.Status);
				Assert.Equal(1000, cancelWorld.Budget);
		}

		[Fact]
		public void Finish_RejectsStaleRequestAfterStateChanges()
		{
				var world = RevealWishes(out _, out _);
				var request = world.RequestFinish(Guid.NewGuid(), "alice", world.Version, Now.AddMinutes(2));
				var proposal = world.ProposeChapter(
						Guid.NewGuid(), "bed", 1, "bob", world.Version, Now.AddMinutes(3));

				Assert.NotSame(request, world.FinishRequest);
				Assert.Equal(FinishRequestStatus.Cancelled, world.FinishRequest!.Status);
				Assert.Same(proposal, world.PendingProposal);
				Assert.Throws<DomainException>(() => world.AgreeFinish(
						request.FinishRequestId, "bob", world.Version, Now.AddMinutes(4)));
				Assert.Equal(1000, world.Budget);
		}

		[Fact]
		public void SavingsOnlyFinish_CompletesOnceWithPrivateKeepsake()
		{
				var world = RevealWishes(out _, out _);
				var request = world.RequestFinish(Guid.NewGuid(), "alice", world.Version, Now.AddMinutes(2));

				var keepsake = world.AgreeFinish(request.FinishRequestId, "bob", world.Version, Now.AddMinutes(3));

				Assert.Equal(ChapterLifecycle.Completed, world.Lifecycle);
				Assert.Equal(FinishRequestStatus.Completed, world.FinishRequest!.Status);
				Assert.Same(keepsake, world.Keepsake);
				Assert.Equal(1000, keepsake.Balance);
				Assert.Empty(keepsake.Inventory);
				Assert.Equal(Now.AddMinutes(3), world.CompletedAtUtc);
				Assert.Throws<DomainException>(() => world.AgreeFinish(
						request.FinishRequestId, "bob", world.Version, Now.AddMinutes(4)));
		}

		[Fact]
		public void Exit_CancelsPendingWorkAndRejectsAllLaterChapterWrites()
		{
				var world = RevealWishes(out _, out _);
				var proposal = world.ProposeChapter(
						Guid.NewGuid(), "weekend-trip", 1, "alice", world.Version, Now.AddMinutes(2));
				var expectedVersion = world.Version;

				world.Exit("bob", expectedVersion, Now.AddMinutes(3));

				Assert.Equal(ChapterLifecycle.Ended, world.Lifecycle);
				Assert.Equal(ProposalStatus.Cancelled, proposal.Status);
				Assert.Null(world.PendingProposal);
				Assert.Equal("participant-bob", world.EndedByParticipantId);
				Assert.False(world.Memberships.Single(member => member.UserName == "bob").IsActive);
				Assert.Equal(1000, world.Budget);
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "bed", 1, "alice", world.Version, Now.AddMinutes(4)));
		}

		[Fact]
		public void StaleVersionAndOutsiderCommandsCannotMutateChapter()
		{
				var world = RevealWishes(out _, out _);

				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "sofa", 1, "alice", world.Version - 1, Now.AddMinutes(2)));
				Assert.Throws<DomainException>(() => world.ProposeChapter(
						Guid.NewGuid(), "sofa", 1, "mallory", world.Version, Now.AddMinutes(2)));
				Assert.Equal(1000, world.Budget);
				Assert.Empty(world.ChapterProposals);
		}

		private static World RevealWishes(out WishSubmission aliceWish, out WishSubmission bobWish)
		{
				var world = CreateChapter();
				world.SubmitChapterWishes(
						"alice",
						["bed", "table-kitchen"],
						false,
						new Dictionary<string, WishReason>(StringComparer.Ordinal)
						{
								["bed"] = WishReason.Comfort,
								["table-kitchen"] = WishReason.Practical,
						},
						1,
						world.Version,
						Now);
				aliceWish = world.Wishes["participant-alice"];

				world.SubmitChapterWishes(
						"bob",
						["sofa"],
						false,
						new Dictionary<string, WishReason>(StringComparer.Ordinal)
						{
								["sofa"] = WishReason.FunTogether,
						},
						1,
						world.Version,
						Now.AddMinutes(1));
				aliceWish = world.Wishes["participant-alice"];
				bobWish = world.Wishes["participant-bob"];
				return world;
		}

		private static ScenarioSnapshot ScenarioSnapshot { get; } = CreateScenario().CreateSnapshot(Hash);

		private static World CreateChapter() => World.CreateChapter(
				"chapter-world-1",
				ScenarioSnapshot,
				[
						WorldMembership.CreateActive(
								"alice", "participant-alice", "Алиса", "Alice", 0,
								"consent-v1", "privacy-v1", "ru", Now),
						WorldMembership.CreateActive(
								"bob", "participant-bob", "Боб", "Bob", 1,
								"consent-v1", "privacy-v1", "en", Now),
				],
				Now);

		private static FirstHomeScenario CreateScenario() => new(
				FirstHomeScenario.DefinitionId,
				FirstHomeScenario.DefinitionVersion,
				new LocalizedScenarioText("Наш первый дом", "Our First Home"),
				new LocalizedScenarioText("Обустройте дом", "Make a home"),
				new LocalizedScenarioText("Ключи у вас", "The keys are yours"),
				new LocalizedScenarioText("Дом готов", "The home is ready"),
				FirstHomeScenario.InitialBalance,
				FirstHomeScenario.VirtualCurrency,
				FirstHomeScenario.WishLimit,
				FirstHomeScenario.PendingProposalLimit,
				FirstHomeScenario.RequiredProposalQuantity,
				false,
				[
						Item("bed", 350, "sleeping-area", 1),
						Item("sofa", 300, "sitting-area", 2),
						Item("table-kitchen", 200, "dining-area", 3),
						Item("game-console", 400, "entertainment-corner", 4),
						Item("weekend-trip", 450, "memory-board", 5),
				],
				Item("reserve", 0, null, 6),
				["comfort", "fun-together", "practical", "i-like-it", "save-for-later"]);

		private static ScenarioCatalogItem Item(string id, long price, string? position, int ordering) =>
				new(
						id,
						price,
						new LocalizedScenarioText($"Название {id}", $"Name {id}"),
						new LocalizedScenarioText($"Описание {id}", $"Description {id}"),
						position,
						ordering);
}
