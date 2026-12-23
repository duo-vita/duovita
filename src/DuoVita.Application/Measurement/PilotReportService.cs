using DuoVita.Contracts;
using DuoVita.Domain;
using Microsoft.Extensions.Options;

namespace DuoVita.Application;

/// <summary>
/// #54 aggregate pilot report (FR-306). The report is a pure projection of stored events: the same
/// stored events always produce identical totals, cohorts below the configured minimum are
/// withheld, and no person-level row, ranking or comparison exists (FR-308).
/// </summary>
public sealed class PilotReportService(
		IMeasurementStore measurementStore,
		IOptions<MeasurementOptions> measurementOptions)
{
		public async Task<PilotReportView> GetReportAsync(
				DateOnly? fromDay,
				DateOnly? toDay,
				SessionContext session,
				CancellationToken cancellationToken)
		{
				session.RequireAdmin();

				var today = DateOnly.FromDateTime(DateTime.UtcNow);
				var to = toDay is null || toDay > today ? today : toDay.Value;
				var from = fromDay ?? to.AddDays(-Math.Max(0, measurementOptions.Value.ReportWindowDays) + 1);
				if (from > to)
				{
						throw new DomainException(DomainErrorCode.Validation, "The report window start must not be after its end.");
				}

				var data = await measurementStore.LoadPilotReportAsync(from, to, cancellationToken);
				var minimumCohort = Math.Max(0, measurementOptions.Value.MinimumCohortSize);
				var belowMinimum = data.CohortSize < minimumCohort;

				return new PilotReportView(
						from,
						to,
						data.CohortSize,
						minimumCohort,
						belowMinimum,
						belowMinimum
								? []
								: data.EventCounts
										.Select(row => new PilotReportEventCountView(row.EventName, row.Day, row.Count))
										.ToList(),
						belowMinimum
								? []
								: data.FeedbackChoiceCounts
										.Select(row => new PilotReportChoiceCountView(row.Choice, row.Count))
										.ToList());
		}
}
