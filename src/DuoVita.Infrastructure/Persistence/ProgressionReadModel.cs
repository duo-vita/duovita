using DuoVita.Application;
using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// Read-only #53 progression projections with the strict membership predicate: outsiders, stale
/// consent/privacy holders and exited participants get no pair context, mirroring the chapter read
/// path. Reads never mutate world state; the world grain stays the single durable writer.
/// </summary>
public sealed class ProgressionReadModel(DuoVitaDbContext dbContext) : IProgressionReadModel
{
		public async Task<PairMembershipRow?> GetCallerPairAsync(string userName, CancellationToken cancellationToken)
		{
				// Same strict predicate as the chapter reads (ListLiveWorldIdsAsync): a stale-consent
				// caller gets no pair context, so /api/progress stays neutral for them.
				var rows = await dbContext.Worlds
						.AsNoTracking()
						.Where(world =>
								world.Lifecycle != "ended" &&
								world.ContactPreventedAtUtc == null &&
								world.Participants.Any(participant =>
										participant.UserName == userName &&
										participant.ExitedAtUtc == null &&
										participant.MembershipStatus != "exited" &&
										(world.ScenarioDefinitionId == null
												? participant.MembershipStatus == null || participant.MembershipStatus == "active"
												: participant.MembershipStatus == "active" &&
													participant.ActiveConsentVersion == PairInvitationService.ActiveConsentVersion &&
													participant.PrivacyVersion == PairInvitationService.CurrentPrivacyVersion &&
													participant.AdultConfirmed == true &&
													participant.PrivacyAcknowledged == true &&
													participant.ParticipantId != null &&
													participant.JoinedAtUtc != null)))
						.OrderBy(world => world.Lifecycle == "completed")
						.ThenBy(world => world.WorldId)
						.Select(world => new
						{
								world.WorldId,
								world.Lifecycle,
								world.ContactPreventedAtUtc,
								Members = world.Participants
										.Where(participant =>
												participant.UserName != null &&
												participant.ExitedAtUtc == null &&
												participant.MembershipStatus != "exited")
										.Select(participant => participant.UserName!)
										.ToList(),
						})
						.ToListAsync(cancellationToken);

				var row = rows.FirstOrDefault(row => row.Members.Contains(userName) && row.Members.Count == 2);
				if (row is null)
				{
						return null;
				}

				return new PairMembershipRow(
						Application.ChapterTransitionEngine.BuildPairKey(row.Members.Min()!, row.Members.Max()!),
						row.WorldId,
						row.Lifecycle ?? string.Empty,
						row.ContactPreventedAtUtc is not null);
		}

		public async Task<ReminderSettingsRecord?> GetSettingsAsync(string userName, CancellationToken cancellationToken)
		{
				var row = await dbContext.ReminderSettings
						.AsNoTracking()
						.SingleOrDefaultAsync(settings => settings.UserName == userName, cancellationToken);
				return row is null
						? null
						: new ReminderSettingsRecord(
								row.UserName,
								row.OptIn,
								row.IanaTimeZone,
								row.QuietStartMinutes,
								row.QuietEndMinutes,
								row.CapPerPendingItem,
								row.UpdatedAtUtc);
		}

		public async Task<IReadOnlyList<ReminderDeliveryRecord>> ListDeliveriesAsync(
				string userName,
				int take,
				CancellationToken cancellationToken)
		{
				var rows = await dbContext.ReminderDeliveries
						.AsNoTracking()
						.Where(delivery => delivery.ParticipantUserName == userName)
						.OrderByDescending(delivery => delivery.CreatedAtUtc)
						.ThenBy(delivery => delivery.DeliveryId)
						.Take(take)
						.ToListAsync(cancellationToken);
				return rows
						.Select(row => new ReminderDeliveryRecord(
								row.DeliveryId,
								row.ParticipantUserName,
								row.PairKey,
								row.ChapterId,
								row.PendingItemId,
								row.Kind,
								row.MessageKey,
								row.CreatedAtUtc))
						.ToList();
		}
}
