using DuoVita.Application;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// #53 T004 reminder decision matrix: opt-in default off, quiet-hour deferral, pause suspension,
/// contact prevention, frequency cap. The delivery claim/enforcement tests live in
/// <see cref="ProgressionReminderStoreTests"/>; this file pins the pure decision function.
/// </summary>
public sealed class ProgressionReminderEvaluationTests
{
		private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

		private static ReminderCandidate Candidate(
				bool optIn = true,
				string? zone = "Europe/Berlin",
				int? quietStart = null,
				int? quietEnd = null,
				int attempts = 0,
				int cap = 1,
				string pairStatus = "active",
				bool contactPrevented = false,
				DateTimeOffset? dueUtc = null,
				string kind = ReminderKinds.WishesPending) => new(
				Guid.NewGuid(),
				"alice|bob",
				"chapter-1",
				"wishes",
				kind,
				"bob",
				optIn,
				zone,
				quietStart,
				quietEnd,
				attempts,
				cap,
				pairStatus,
				contactPrevented,
				dueUtc ?? Now.AddMinutes(-5));

		[Fact]
		public void OptOut_DefaultsAreOffAndProduceZeroDeliveries()
		{
				var decision = ReminderEvaluation.Evaluate(Candidate(optIn: false), Now);
				Assert.Equal(ReminderAction.Skip, decision.Action);
				Assert.Equal(ReminderSuppressionReasons.OptOut, decision.Reason);
		}

		[Fact]
		public void ContactPrevented_StopsDeliveryPermanently()
		{
				var decision = ReminderEvaluation.Evaluate(Candidate(contactPrevented: true), Now);
				Assert.Equal(ReminderAction.Suppress, decision.Action);
				Assert.Equal(ReminderSuppressionReasons.ContactPrevented, decision.Reason);
		}

		[Fact]
		public void PausedPair_DefersWithoutDropping()
		{
				var decision = ReminderEvaluation.Evaluate(Candidate(pairStatus: "paused"), Now);
				Assert.Equal(ReminderAction.Defer, decision.Action);
				Assert.Equal(ReminderSuppressionReasons.PairPaused, decision.Reason);
				Assert.NotNull(decision.NextDueUtc);
				Assert.True(decision.NextDueUtc > Now);
		}

		[Fact]
		public void MissingOrInvalidZone_SkipsDelivery()
		{
				Assert.Equal(
						ReminderSuppressionReasons.NoTimeZone,
						ReminderEvaluation.Evaluate(Candidate(zone: null), Now).Reason);
				Assert.Equal(
						ReminderSuppressionReasons.InvalidTimeZone,
						ReminderEvaluation.Evaluate(Candidate(zone: "Mars/Olympus"), Now).Reason);
		}

		[Fact]
		public void FrequencyCap_SuppressesFurtherDeliveries()
		{
				var decision = ReminderEvaluation.Evaluate(
						Candidate(attempts: 1, cap: 1),
						Now);
				Assert.Equal(ReminderAction.Suppress, decision.Action);
				Assert.Equal(ReminderSuppressionReasons.CapReached, decision.Reason);
		}

		[Fact]
		public void InsideQuietHours_DefersToExactlyOneInstantAfterTheWindow()
		{
				// 2026-06-15 03:00 UTC = 05:00 Berlin, inside 22:00-07:00. Deferred once to 07:00 local.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero);
				var decision = ReminderEvaluation.Evaluate(
						Candidate(quietStart: 22 * 60, quietEnd: 7 * 60, dueUtc: dueUtc),
						Now);

				Assert.Equal(ReminderAction.Defer, decision.Action);
				Assert.Equal(ReminderSuppressionReasons.QuietHours, decision.Reason);
				Assert.Equal(new DateTimeOffset(2026, 6, 15, 5, 0, 0, TimeSpan.Zero), decision.NextDueUtc);

				// After deferral the effective due instant (07:00 Berlin) is outside the window: delivery
				// happens, and the original stored UTC deadline was never rewritten.
				var afterWindow = ReminderEvaluation.Evaluate(
						Candidate(quietStart: 22 * 60, quietEnd: 7 * 60, dueUtc: decision.NextDueUtc),
						decision.NextDueUtc!.Value.AddMinutes(1));
				Assert.Equal(ReminderAction.Deliver, afterWindow.Action);
				Assert.Equal(ReminderMessageKeys.WishesPending, afterWindow.MessageKey);
		}

		[Fact]
		public void NotYetDue_DefersWithoutChanges()
		{
				var decision = ReminderEvaluation.Evaluate(Candidate(dueUtc: Now.AddMinutes(10)), Now);
				Assert.Equal(ReminderAction.Defer, decision.Action);
				Assert.Equal(Now.AddMinutes(10), decision.NextDueUtc);
		}

		[Fact]
		public void DeliverableCandidate_CarriesTheKindMessageKey()
		{
				Assert.Equal(
						ReminderMessageKeys.ProposalPending,
						ReminderEvaluation.Evaluate(Candidate(kind: ReminderKinds.ProposalPending), Now).MessageKey);
		}
}
