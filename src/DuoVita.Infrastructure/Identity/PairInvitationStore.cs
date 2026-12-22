using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DuoVita.Application;
using DuoVita.Domain;
using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DuoVita.Infrastructure.Identity;

/// <summary>
/// EF/Npgsql store for synthetic invitations and chapter membership. Invitation acceptance is the only
/// operation in this slice that creates a chapter; the status transition and both active memberships
/// commit in one database transaction without introducing external onboarding.
/// </summary>
public sealed class PairInvitationStore(DuoVitaDbContext dbContext) : IChapterMembership
{
		public async Task<ChapterMembershipSnapshot?> GetChapterMembershipAsync(
				string chapterId,
				string actorUserName,
				CancellationToken cancellationToken)
		{
				var normalizedActor = NormalizeRequiredIdentity(actorUserName);
				var membership = await dbContext.WorldParticipants
						.AsNoTracking()
						.SingleOrDefaultAsync(
								participant => participant.WorldId == chapterId && participant.UserName == normalizedActor,
								cancellationToken);

				if (membership is null ||
						membership.ParticipantId is null ||
						membership.ActiveConsentVersion is null ||
						!Enum.TryParse<MembershipStatus>(membership.MembershipStatus, true, out var status))
				{
						return null;
				}

				return new ChapterMembershipSnapshot(
						membership.WorldId,
						membership.UserName,
						membership.ParticipantId,
						membership.Order,
						status,
						membership.ActiveConsentVersion,
						string.Equals(
								membership.ActiveConsentVersion,
								PairInvitationService.ActiveConsentVersion,
								StringComparison.Ordinal) &&
						string.Equals(
								membership.PrivacyVersion,
								PairInvitationService.CurrentPrivacyVersion,
								StringComparison.Ordinal),
						membership.AdultConfirmed == true,
						membership.PrivacyAcknowledged == true,
						membership.JoinedAtUtc,
						membership.ExitedAtUtc);
		}

		public async Task<PairInvitationOperationResult> CreatePairInvitationAsync(
				PairInvitationCreation creation,
				CancellationToken cancellationToken)
		{
				var inviterName = NormalizeRequiredIdentity(creation.InviterUserName);
				var inviteeName = NormalizeRequiredIdentity(creation.InviteeUserName);
				var pairKey = BuildPairKey(inviterName, inviteeName);
				if (!string.Equals(pairKey, creation.PairKey, StringComparison.Ordinal))
				{
						return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
				}

				dbContext.ChangeTracker.Clear();
				await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
				try
				{
						await LockPairAsync(pairKey, cancellationToken);
						if (await HasActiveChapterAsync(
								inviterName,
								inviteeName,
								creation.ScenarioDefinitionId,
								creation.ScenarioDefinitionVersion,
								cancellationToken))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
						}

						var existing = await LockPendingInvitationAsync(
								pairKey,
								creation.ScenarioDefinitionId,
								creation.ScenarioDefinitionVersion,
								cancellationToken);

						if (existing is not null)
						{
								if (existing.ExpiresAtUtc > creation.CreatedAtUtc)
								{
										await transaction.RollbackAsync(cancellationToken);
										return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
								}

								existing.Status = PairInvitationStatus.Expired;
								existing.ResolvedAtUtc = creation.CreatedAtUtc;
						}

						var inviter = await RequireSyntheticParticipantAsync(creation.InviterUserName, cancellationToken);
						var invitee = await RequireSyntheticParticipantAsync(creation.InviteeUserName, cancellationToken);
						if (string.Equals(inviter.UserName, invitee.UserName, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
						}

						dbContext.SyntheticPairInvitations.Add(new SyntheticPairInvitationEntity
						{
								InvitationId = creation.InvitationId,
								InviterUserName = inviter.UserName,
								InviteeUserName = invitee.UserName,
								PairKey = pairKey,
								TokenHash = creation.TokenHash,
								Status = PairInvitationStatus.Pending,
								ScenarioDefinitionId = creation.ScenarioDefinitionId,
								ScenarioDefinitionVersion = creation.ScenarioDefinitionVersion,
								InviterAdultConfirmed = creation.InviterAdultConfirmed,
								InviterPrivacyAcknowledged = creation.InviterPrivacyAcknowledged,
								InviterPrivacyVersion = creation.InviterPrivacyVersion,
								InviterLocale = creation.InviterLocale,
								ExpiresAtUtc = creation.ExpiresAtUtc,
								CreatedAtUtc = creation.CreatedAtUtc,
						});

						await dbContext.SaveChangesAsync(cancellationToken);
						await transaction.CommitAsync(cancellationToken);
						dbContext.ChangeTracker.Clear();
						return new PairInvitationOperationResult(PairInvitationStoreStatus.Succeeded);
				}
				catch (DbUpdateException exception) when (IsUniqueViolation(exception))
				{
						await TryRollbackAsync(transaction, cancellationToken);
						dbContext.ChangeTracker.Clear();
						return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
				}
				catch
				{
						await TryRollbackAsync(transaction, cancellationToken);
						dbContext.ChangeTracker.Clear();
						throw;
				}
		}

		public async Task<PairInvitationOperationResult> AcceptPairInvitationAsync(
				PairInvitationAcceptance acceptance,
				CancellationToken cancellationToken)
		{
				var invitationPairKey = await dbContext.SyntheticPairInvitations
						.AsNoTracking()
						.Where(invitation => invitation.InvitationId == acceptance.InvitationId)
						.Select(invitation => invitation.PairKey)
						.SingleOrDefaultAsync(cancellationToken);
				if (invitationPairKey is null)
				{
						return new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound);
				}

				dbContext.ChangeTracker.Clear();
				await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
				try
				{
						await LockPairAsync(invitationPairKey, cancellationToken);
						var invitation = await LockInvitationAsync(acceptance.InvitationId, cancellationToken);
						if (invitation is null ||
								!TokenHashesEqual(invitation.TokenHash, acceptance.TokenHash) ||
								!string.Equals(invitation.InviteeUserName, acceptance.ActorUserName, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound);
						}

						if (string.Equals(invitation.Status, PairInvitationStatus.Accepted, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return IsSameAcceptance(invitation, acceptance) && invitation.CreatedWorldId is not null
										? new PairInvitationOperationResult(
												PairInvitationStoreStatus.Succeeded,
												invitation.CreatedWorldId,
												invitation.ResolvedAtUtc)
										: new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
						}

						if (!string.Equals(invitation.Status, PairInvitationStatus.Pending, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound);
						}

						if (invitation.ExpiresAtUtc <= acceptance.AcceptedAtUtc)
						{
								invitation.Status = PairInvitationStatus.Expired;
								invitation.ResolvedAtUtc = acceptance.AcceptedAtUtc;
								await dbContext.SaveChangesAsync(cancellationToken);
								await transaction.CommitAsync(cancellationToken);
								dbContext.ChangeTracker.Clear();
								return new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound);
						}

						if (await HasActiveChapterAsync(
								invitation.InviterUserName,
								invitation.InviteeUserName,
								invitation.ScenarioDefinitionId,
								invitation.ScenarioDefinitionVersion,
								cancellationToken))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
						}

						var inviter = await RequireSyntheticParticipantAsync(invitation.InviterUserName, cancellationToken);
						var invitee = await RequireSyntheticParticipantAsync(invitation.InviteeUserName, cancellationToken);
						var scenario = await dbContext.Worlds
								.AsNoTracking()
								.Where(world =>
										world.ScenarioDefinitionId == FirstHomeScenario.DefinitionId &&
										world.ScenarioDefinitionVersion == FirstHomeScenario.DefinitionVersion &&
										world.ScenarioSnapshotJson != null &&
										world.ScenarioSnapshotHash != null)
								.OrderBy(world => world.CreatedAtUtc)
								.FirstOrDefaultAsync(cancellationToken)
								?? throw new InvalidOperationException("The approved first-home scenario snapshot is unavailable.");
						var validatedScenario = WorldStateStore.RestoreScenario(scenario);
						var snapshotJson = WorldStateStore.CanonicalizeScenarioSnapshotJson(
								RequiredScenarioSnapshotJson(scenario));

						var chapterId = $"first-home-{Guid.NewGuid():N}";
						var joinedAtUtc = acceptance.AcceptedAtUtc;
						var inviterMembership = WorldMembership.CreateActive(
								inviter.UserName,
								$"participant-{Guid.NewGuid():N}",
								inviter.DisplayNameRu,
								inviter.DisplayNameEn,
								0,
								acceptance.ActiveConsentVersion,
								invitation.InviterPrivacyVersion,
								invitation.InviterLocale,
								joinedAtUtc);
						var inviteeMembership = WorldMembership.CreateActive(
								invitee.UserName,
								$"participant-{Guid.NewGuid():N}",
								invitee.DisplayNameRu,
								invitee.DisplayNameEn,
								1,
								acceptance.ActiveConsentVersion,
								acceptance.PrivacyVersion,
								acceptance.Locale,
								joinedAtUtc);

						var world = new WorldEntity
						{
								WorldId = chapterId,
								Version = 1,
								ScenarioDefinitionId = FirstHomeScenario.DefinitionId,
								ScenarioDefinitionVersion = FirstHomeScenario.DefinitionVersion,
								ScenarioSnapshotHash = validatedScenario.DefinitionHash,
								ScenarioSnapshotJson = snapshotJson,
								Lifecycle = ChapterLifecycle.Arrival.ToString().ToLowerInvariant(),
								Budget = FirstHomeScenario.InitialBalance,
								Currency = FirstHomeScenario.VirtualCurrency,
								CreatedAtUtc = joinedAtUtc,
						};
						world.Participants.Add(ToParticipantEntity(chapterId, inviterMembership));
						world.Participants.Add(ToParticipantEntity(chapterId, inviteeMembership));

						var eventId = Guid.NewGuid();
						dbContext.Worlds.Add(world);
						dbContext.OutboxEvents.Add(new OutboxEventEntity
						{
								EventId = eventId,
								WorldId = chapterId,
								Type = "chapter.created",
								PayloadJson = JsonSerializer.Serialize(new
								{
										eventId,
										chapterId,
										version = world.Version,
										occurredAtUtc = joinedAtUtc,
								}),
								OccurredAtUtc = joinedAtUtc,
								CreatedAtUtc = joinedAtUtc,
								Attempts = 0,
						});

						invitation.Status = PairInvitationStatus.Accepted;
						invitation.InviteeAdultConfirmed = acceptance.AdultConfirmed;
						invitation.InviteePrivacyAcknowledged = acceptance.PrivacyAcknowledged;
						invitation.InviteePrivacyVersion = acceptance.PrivacyVersion;
						invitation.InviteeLocale = acceptance.Locale;
						invitation.ResolvedAtUtc = acceptance.AcceptedAtUtc;
						invitation.CreatedWorldId = chapterId;

						await dbContext.SaveChangesAsync(cancellationToken);
						await transaction.CommitAsync(cancellationToken);
						dbContext.ChangeTracker.Clear();
						return new PairInvitationOperationResult(
								PairInvitationStoreStatus.Succeeded,
								chapterId,
								acceptance.AcceptedAtUtc);
				}
				catch (DbUpdateException exception) when (IsUniqueViolation(exception))
				{
						await TryRollbackAsync(transaction, cancellationToken);
						dbContext.ChangeTracker.Clear();
						return new PairInvitationOperationResult(PairInvitationStoreStatus.Conflict);
				}
				catch
				{
						await TryRollbackAsync(transaction, cancellationToken);
						dbContext.ChangeTracker.Clear();
						throw;
				}
		}

		public async Task<PairInvitationOperationResult> ResolvePairInvitationAsync(
				PairInvitationResolutionCommand resolution,
				CancellationToken cancellationToken)
		{
				dbContext.ChangeTracker.Clear();
				await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
				try
				{
						var invitation = await LockInvitationAsync(resolution.InvitationId, cancellationToken);
						if (invitation is null)
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound);
						}

						var expectedActor = resolution.Resolution == PairInvitationResolution.Declined
								? invitation.InviteeUserName
								: invitation.InviterUserName;
						if (!string.Equals(expectedActor, resolution.ActorUserName, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(PairInvitationStoreStatus.Forbidden);
						}

						if (!string.Equals(invitation.Status, PairInvitationStatus.Pending, StringComparison.Ordinal))
						{
								await transaction.RollbackAsync(cancellationToken);
								return new PairInvitationOperationResult(
										invitation.ExpiresAtUtc <= resolution.ResolvedAtUtc
												? PairInvitationStoreStatus.NotFound
												: PairInvitationStoreStatus.Conflict);
						}

						if (invitation.ExpiresAtUtc <= resolution.ResolvedAtUtc)
						{
								invitation.Status = PairInvitationStatus.Expired;
						}
						else
						{
								invitation.Status = resolution.Resolution == PairInvitationResolution.Declined
										? PairInvitationStatus.Declined
										: PairInvitationStatus.Revoked;
						}

						invitation.ResolvedAtUtc = resolution.ResolvedAtUtc;
						await dbContext.SaveChangesAsync(cancellationToken);
						await transaction.CommitAsync(cancellationToken);
						dbContext.ChangeTracker.Clear();
						return string.Equals(invitation.Status, PairInvitationStatus.Expired, StringComparison.Ordinal)
								? new PairInvitationOperationResult(PairInvitationStoreStatus.NotFound)
								: new PairInvitationOperationResult(
										PairInvitationStoreStatus.Succeeded,
										null,
										resolution.ResolvedAtUtc);
				}
				catch
				{
						await TryRollbackAsync(transaction, cancellationToken);
						dbContext.ChangeTracker.Clear();
						throw;
				}
		}

		private Task<int> LockPairAsync(string pairKey, CancellationToken cancellationToken) =>
				dbContext.Database.ExecuteSqlInterpolatedAsync(
						$"SELECT pg_advisory_xact_lock(hashtextextended({pairKey}, 0))",
						cancellationToken);

		private Task<bool> HasActiveChapterAsync(
				string firstUserName,
				string secondUserName,
				string scenarioDefinitionId,
				int scenarioDefinitionVersion,
				CancellationToken cancellationToken) =>
				dbContext.Worlds.AnyAsync(world =>
						world.ScenarioDefinitionId == scenarioDefinitionId &&
						world.ScenarioDefinitionVersion == scenarioDefinitionVersion &&
						world.Lifecycle != "completed" &&
						world.Lifecycle != "ended" &&
						world.Participants.Count == 2 &&
						world.Participants.Any(participant =>
								participant.UserName == firstUserName &&
								participant.MembershipStatus == "active" &&
								participant.ExitedAtUtc == null) &&
						world.Participants.Any(participant =>
								participant.UserName == secondUserName &&
								participant.MembershipStatus == "active" &&
								participant.ExitedAtUtc == null),
						cancellationToken);

		private Task<SyntheticPairInvitationEntity?> LockPendingInvitationAsync(
				string pairKey,
				string scenarioDefinitionId,
				int scenarioDefinitionVersion,
				CancellationToken cancellationToken) =>
				dbContext.SyntheticPairInvitations
						.FromSqlInterpolated($"""
								SELECT *
								FROM "SyntheticPairInvitations" AS i
								WHERE i."PairKey" = {pairKey}
									AND i."ScenarioDefinitionId" = {scenarioDefinitionId}
									AND i."ScenarioDefinitionVersion" = {scenarioDefinitionVersion}
									AND i."Status" = 'pending'
								FOR UPDATE
								""")
						.SingleOrDefaultAsync(cancellationToken);

		private Task<SyntheticPairInvitationEntity?> LockInvitationAsync(
				Guid invitationId,
				CancellationToken cancellationToken) =>
				dbContext.SyntheticPairInvitations
						.FromSqlInterpolated($"""
								SELECT *
								FROM "SyntheticPairInvitations" AS i
								WHERE i."InvitationId" = {invitationId}
								FOR UPDATE
								""")
						.SingleOrDefaultAsync(cancellationToken);

		private async Task<SyntheticUserEntity> RequireSyntheticParticipantAsync(
				string userName,
				CancellationToken cancellationToken)
		{
				var normalized = NormalizeRequiredIdentity(userName);
				var user = await dbContext.SyntheticUsers.SingleOrDefaultAsync(
						candidate => candidate.UserName == normalized,
						cancellationToken);
				var roles = user?.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
				if (user is null ||
						roles.Contains(SyntheticRoles.Admin, StringComparer.Ordinal) ||
						!roles.Contains(SyntheticRoles.Participant, StringComparer.Ordinal))
				{
						throw new DomainException(DomainErrorCode.Forbidden, "Invitation requires an existing synthetic participant.");
				}

				return user;
		}

		private static WorldParticipantEntity ToParticipantEntity(
				string chapterId,
				WorldMembership membership) => new()
		{
				WorldId = chapterId,
				UserName = membership.UserName,
				ParticipantId = membership.ParticipantId,
				Order = membership.Order,
				DisplayNameRu = membership.DisplayNameRu,
				DisplayNameEn = membership.DisplayNameEn,
				MembershipStatus = membership.Status.ToString().ToLowerInvariant(),
				ActiveConsentVersion = membership.ActiveConsentVersion,
				AdultConfirmed = membership.AdultConfirmed,
				PrivacyAcknowledged = membership.PrivacyAcknowledged,
				PrivacyVersion = membership.PrivacyVersion,
				Locale = membership.Locale,
				JoinedAtUtc = membership.JoinedAtUtc,
				ExitedAtUtc = membership.ExitedAtUtc,
		};

		private static bool TokenHashesEqual(string stored, string supplied) =>
				stored.Length == supplied.Length &&
				CryptographicOperations.FixedTimeEquals(
						Encoding.ASCII.GetBytes(stored),
						Encoding.ASCII.GetBytes(supplied));

		private static bool IsSameAcceptance(
				SyntheticPairInvitationEntity invitation,
				PairInvitationAcceptance acceptance) =>
				invitation.InviteeAdultConfirmed == acceptance.AdultConfirmed &&
				invitation.InviteePrivacyAcknowledged == acceptance.PrivacyAcknowledged &&
				string.Equals(invitation.InviteePrivacyVersion, acceptance.PrivacyVersion, StringComparison.Ordinal) &&
				string.Equals(invitation.InviteeLocale, acceptance.Locale, StringComparison.Ordinal);

		private static bool IsUniqueViolation(DbUpdateException exception) =>
				exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

		private static string BuildPairKey(string first, string second)
		{
				var identities = new[] { first, second };
				Array.Sort(identities, StringComparer.Ordinal);
				return string.Join('|', identities);
		}

		private static string RequiredScenarioSnapshotJson(WorldEntity world) =>
				string.IsNullOrWhiteSpace(world.ScenarioSnapshotJson)
						? throw new InvalidDataException("The approved scenario snapshot JSON is required.")
						: world.ScenarioSnapshotJson;

		private static string NormalizeRequiredIdentity(string userName)
		{
				var normalized = userName?.Trim().ToLowerInvariant();
				if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > WorldMembership.MaxUserNameLength)
				{
						throw new DomainException(DomainErrorCode.Validation, "Synthetic user name is invalid.");
				}

				return normalized;
		}

		private static async Task TryRollbackAsync(
				Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
				CancellationToken cancellationToken)
		{
				try
				{
						await transaction.RollbackAsync(cancellationToken);
				}
				catch (ObjectDisposedException)
				{
						// The failed operation may already have disposed the transaction.
				}
		}
}
