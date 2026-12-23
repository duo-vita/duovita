using DuoVita.Application;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>#53 T003: deterministic transition selection from an approved sequence snapshot.</summary>
public sealed class ChapterTransitionEngineTests
{
		private static readonly ScenarioSequenceSnapshot TwoEntrySequence = new(
				"core-v1",
				1,
				[
						new ScenarioSequenceEntrySnapshot(1, "first-home", 1, "hash-first-home"),
						new ScenarioSequenceEntrySnapshot(2, "second-home", 1, "hash-second-home"),
				]);

		private static readonly ScenarioSequenceSnapshot ExhaustedSequence = new(
				"core-v1",
				1,
				[new ScenarioSequenceEntrySnapshot(1, "first-home", 1, "hash-first-home")]);

		[Fact]
		public void Selection_IsDeterministicForIdenticalInputs()
		{
				var plans = Enumerable.Range(0, 50)
						.Select(_ => ChapterTransitionEngine.PlanNextTransition(
								TwoEntrySequence,
								"alice|bob",
								"chapter-1",
								"first-home"))
						.ToList();

				var expected = plans[0];
				Assert.NotNull(expected);
				Assert.Equal(TransitionPlan.AdvancedState, expected.ResultState);
				Assert.Equal("second-home", expected.NextScenarioDefinitionId);
				Assert.Equal(2, expected.NextPosition);
				Assert.All(plans, plan => Assert.Equal(expected, plan));
		}

		[Fact]
		public void ExhaustedSequence_ProducesNeutralSequenceCompleteStateWithoutNextScenario()
		{
				var plan = ChapterTransitionEngine.PlanNextTransition(
						ExhaustedSequence,
						"alice|bob",
						"chapter-1",
						"first-home");

				Assert.NotNull(plan);
				Assert.Equal(TransitionPlan.SequenceCompleteState, plan.ResultState);
				Assert.Null(plan.NextScenarioDefinitionId);
				Assert.Equal(2, plan.NextPosition);
		}

		[Fact]
		public void ForeignScenarioDefinition_NeverProducesATransition()
		{
				Assert.Null(ChapterTransitionEngine.PlanNextTransition(
						TwoEntrySequence,
						"alice|bob",
						"chapter-9",
						"not-in-sequence"));
		}

		[Fact]
		public void TransitionKey_BindsPairChapterAndSequenceVersion()
		{
				Assert.Equal(
						"alice|bob|chapter-1|1",
						ChapterTransitionEngine.BuildTransitionKey("alice|bob", "chapter-1", "1"));
				Assert.NotEqual(
						ChapterTransitionEngine.BuildTransitionKey("alice|bob", "chapter-1", "1"),
						ChapterTransitionEngine.BuildTransitionKey("alice|bob", "chapter-1", "2"));
				Assert.NotEqual(
						ChapterTransitionEngine.BuildTransitionKey("alice|bob", "chapter-1", "1"),
						ChapterTransitionEngine.BuildTransitionKey("alice|carol", "chapter-1", "1"));
		}

		[Fact]
		public void PairKey_IsOrderIndependentAndCanonical()
		{
				Assert.Equal(
						ChapterTransitionEngine.BuildPairKey("bob", "alice"),
						ChapterTransitionEngine.BuildPairKey("alice", "bob"));
				Assert.Equal("alice|bob", ChapterTransitionEngine.BuildPairKey("bob", "alice"));
		}

		[Fact]
		public void InvalidSequences_AreRejected()
		{
				Assert.Throws<ArgumentException>(() => ChapterTransitionEngine.PlanNextTransition(
						new ScenarioSequenceSnapshot("core-v1", 1, []),
						"alice|bob",
						"chapter-1",
						"first-home"));
				Assert.Throws<ArgumentException>(() => ChapterTransitionEngine.PlanNextTransition(
						new ScenarioSequenceSnapshot(
								"core-v1",
								1,
								[
										new ScenarioSequenceEntrySnapshot(1, "first-home", 1, "hash-a"),
										new ScenarioSequenceEntrySnapshot(1, "second-home", 1, "hash-b"),
								]),
						"alice|bob",
						"chapter-1",
						"first-home"));
		}
}
