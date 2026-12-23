namespace DuoVita.Application;

/// <summary>
/// FR-201: pure, deterministic selection over (sequence snapshot, completed chapter state). No
/// clock, no I/O, no randomness: identical inputs always produce the identical plan, so any number
/// of racing triggers, restarts or replays converge on exactly one committed transition (the
/// (pairKey, fromChapterId, sequenceVersion) idempotency key enforces the single durable write).
/// </summary>
public static class ChapterTransitionEngine
{
		/// <summary>
		/// Idempotency key for one transition (pairKey, fromChapterId, sequenceVersion). Repeated
		/// triggers for the same completed chapter and sequence version share this key.
		/// </summary>
		public static string BuildTransitionKey(string pairKey, string fromChapterId, string sequenceVersion) =>
				$"{pairKey}|{fromChapterId}|{sequenceVersion}";

		/// <summary>
		/// Canonical unordered pair key, identical to the pair-invitation store: sorted user names
		/// joined with '|'. Kept as one shared helper so every writer derives the same value.
		/// </summary>
		public static string BuildPairKey(string first, string second)
		{
				var identities = new[] { first, second };
				Array.Sort(identities, StringComparer.Ordinal);
				return string.Join('|', identities);
		}

		/// <summary>
		/// Selects the next step after <paramref name="completedChapterId"/> (a chapter whose scenario
		/// definition is the completed sequence entry). Returns null when the completed chapter's
		/// scenario is not part of the sequence, so foreign/completed worlds never produce transitions.
		/// </summary>
		public static TransitionPlan? PlanNextTransition(
				ScenarioSequenceSnapshot sequence,
				string pairKey,
				string completedChapterId,
				string completedScenarioDefinitionId)
		{
				Validate(sequence, pairKey, completedChapterId);

				var completedEntry = sequence.Entries
						.OrderBy(entry => entry.Position)
						.FirstOrDefault(entry => string.Equals(
								entry.ScenarioDefinitionId,
								completedScenarioDefinitionId,
								StringComparison.Ordinal));
				if (completedEntry is null)
				{
						return null;
				}

				var nextEntry = sequence.Entries
						.OrderBy(entry => entry.Position)
						.FirstOrDefault(entry => entry.Position > completedEntry.Position);

				var transitionKey = BuildTransitionKey(
						pairKey,
						completedChapterId,
						sequence.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
				return nextEntry is null
						? new TransitionPlan(
								pairKey,
								sequence.SequenceId,
								sequence.Version,
								completedChapterId,
								completedScenarioDefinitionId,
								completedEntry.Position + 1,
								NextScenarioDefinitionId: null,
								TransitionPlan.SequenceCompleteState)
						: new TransitionPlan(
								pairKey,
								sequence.SequenceId,
								sequence.Version,
								completedChapterId,
								completedScenarioDefinitionId,
								nextEntry.Position,
								nextEntry.ScenarioDefinitionId,
								TransitionPlan.AdvancedState);
		}

		private static void Validate(
				ScenarioSequenceSnapshot sequence,
				string pairKey,
				string completedChapterId)
		{
				if (string.IsNullOrWhiteSpace(sequence.SequenceId))
				{
						throw new ArgumentException("Sequence id is required.", nameof(sequence));
				}

				if (sequence.Version < 1)
				{
						throw new ArgumentException("Sequence version must be positive.", nameof(sequence));
				}

				if (sequence.Entries.Count == 0)
				{
						throw new ArgumentException("A sequence requires at least one entry.", nameof(sequence));
				}

				if (sequence.Entries.Select(entry => entry.Position).Distinct().Count() != sequence.Entries.Count)
				{
						throw new ArgumentException("Sequence entry positions must be unique.", nameof(sequence));
				}

				if (string.IsNullOrWhiteSpace(pairKey))
				{
						throw new ArgumentException("Pair key is required.", nameof(pairKey));
				}

				if (string.IsNullOrWhiteSpace(completedChapterId))
				{
						throw new ArgumentException("Completed chapter id is required.", nameof(completedChapterId));
				}
		}
}
