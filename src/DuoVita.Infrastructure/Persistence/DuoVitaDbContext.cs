using Microsoft.EntityFrameworkCore;

namespace DuoVita.Infrastructure.Persistence;

/// <summary>
/// Application DbContext: world snapshot/read model, purchases, outbox, idempotency and synthetic users.
/// The world grain is the only writer for world state; this context is never used to bypass it.
/// </summary>
public sealed class DuoVitaDbContext(DbContextOptions<DuoVitaDbContext> options) : DbContext(options)
{
    public DbSet<WorldEntity> Worlds => Set<WorldEntity>();

    public DbSet<WorldParticipantEntity> WorldParticipants => Set<WorldParticipantEntity>();

    public DbSet<WorldInventoryEntity> WorldInventory => Set<WorldInventoryEntity>();

    public DbSet<PurchaseEntity> Purchases => Set<PurchaseEntity>();

    public DbSet<OutboxEventEntity> OutboxEvents => Set<OutboxEventEntity>();

    public DbSet<IdempotencyEntity> IdempotencyKeys => Set<IdempotencyEntity>();

    public DbSet<WorldWishEntity> WorldWishes => Set<WorldWishEntity>();

    public DbSet<ChapterFinishRequestEntity> ChapterFinishRequests => Set<ChapterFinishRequestEntity>();

    public DbSet<ChapterKeepsakeEntity> ChapterKeepsakes => Set<ChapterKeepsakeEntity>();

    public DbSet<SyntheticPairInvitationEntity> SyntheticPairInvitations => Set<SyntheticPairInvitationEntity>();

    public DbSet<SyntheticUserEntity> SyntheticUsers => Set<SyntheticUserEntity>();

    public DbSet<ChapterMessageEntity> ChapterMessages => Set<ChapterMessageEntity>();

    public DbSet<ChapterReportEntity> ChapterReports => Set<ChapterReportEntity>();

    public DbSet<OperatorAuditEntryEntity> OperatorAuditEntries => Set<OperatorAuditEntryEntity>();

    public DbSet<ScenarioSequenceEntity> ScenarioSequences => Set<ScenarioSequenceEntity>();

    public DbSet<ScenarioSequenceEntryEntity> ScenarioSequenceEntries => Set<ScenarioSequenceEntryEntity>();

    public DbSet<PairTransitionEntity> PairTransitions => Set<PairTransitionEntity>();

    public DbSet<PairProgressEntity> PairProgress => Set<PairProgressEntity>();

    public DbSet<ReminderSettingsEntity> ReminderSettings => Set<ReminderSettingsEntity>();

    public DbSet<ReminderScheduleEntity> ReminderSchedules => Set<ReminderScheduleEntity>();

    public DbSet<ReminderDeliveryEntity> ReminderDeliveries => Set<ReminderDeliveryEntity>();

    public DbSet<ChapterFeedbackAnswerEntity> ChapterFeedbackAnswers => Set<ChapterFeedbackAnswerEntity>();

    public DbSet<ProductEventEntity> ProductEvents => Set<ProductEventEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorldEntity>(entity =>
        {
            entity.HasKey(world => world.WorldId);
            entity.Property(world => world.WorldId).HasMaxLength(64);
            entity.Property(world => world.ScenarioDefinitionId).HasMaxLength(64);
            entity.Property(world => world.ScenarioSnapshotHash).HasMaxLength(64);
            entity.Property(world => world.Lifecycle).HasMaxLength(16);
            entity.Property(world => world.Currency).HasMaxLength(3);
            entity.Property(world => world.EndedByParticipantId).HasMaxLength(64);
            entity.Property(world => world.Version).IsConcurrencyToken();
            entity.HasMany(world => world.Participants)
                .WithOne()
                .HasForeignKey(participant => participant.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(world => world.Inventory)
                .WithOne()
                .HasForeignKey(item => item.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(world => world.Wishes)
                .WithOne()
                .HasForeignKey(wish => wish.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(world => world.FinishRequest)
                .WithOne()
                .HasForeignKey<ChapterFinishRequestEntity>(finish => finish.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(world => world.Keepsake)
                .WithOne()
                .HasForeignKey<ChapterKeepsakeEntity>(keepsake => keepsake.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorldParticipantEntity>(entity =>
        {
            entity.HasKey(participant => new { participant.WorldId, participant.UserName });
            entity.Property(participant => participant.WorldId).HasMaxLength(64);
            entity.Property(participant => participant.UserName).HasMaxLength(32);
            entity.Property(participant => participant.ParticipantId).HasMaxLength(64);
            entity.Property(participant => participant.DisplayNameRu).HasMaxLength(100);
            entity.Property(participant => participant.DisplayNameEn).HasMaxLength(100);
            entity.Property(participant => participant.MembershipStatus).HasMaxLength(16);
            entity.Property(participant => participant.ActiveConsentVersion).HasMaxLength(64);
            entity.Property(participant => participant.PrivacyVersion).HasMaxLength(64);
            entity.Property(participant => participant.Locale).HasMaxLength(2);
            entity.HasIndex(participant => new { participant.WorldId, participant.Order }).IsUnique();
            entity.HasIndex(participant => new { participant.WorldId, participant.ParticipantId })
                .IsUnique()
                .HasFilter("\"ParticipantId\" IS NOT NULL");
        });

        modelBuilder.Entity<WorldInventoryEntity>(entity =>
        {
            entity.HasKey(item => new { item.WorldId, item.ItemId });
            entity.Property(item => item.WorldId).HasMaxLength(64);
            entity.Property(item => item.ItemId).HasMaxLength(64);
        });

        modelBuilder.Entity<PurchaseEntity>(entity =>
        {
            entity.HasKey(purchase => purchase.PurchaseId);
            entity.Property(purchase => purchase.WorldId).HasMaxLength(64);
            entity.Property(purchase => purchase.ItemId).HasMaxLength(64);
            entity.Property(purchase => purchase.Status).HasMaxLength(16);
            entity.Property(purchase => purchase.ProposedBy).HasMaxLength(32);
            entity.Property(purchase => purchase.ConfirmedBy).HasMaxLength(32);
            entity.Property(purchase => purchase.Note).HasMaxLength(280);
            entity.Property(purchase => purchase.ResolvedBy).HasMaxLength(32);
            entity.Property(purchase => purchase.Resolution).HasMaxLength(16);
            entity.HasIndex(purchase => new { purchase.WorldId, purchase.CreatedAtUtc });
            entity.HasIndex(purchase => purchase.WorldId)
                .IsUnique()
                .HasFilter("\"Status\" = 'pending'");
        });

        modelBuilder.Entity<WorldWishEntity>(entity =>
        {
            entity.HasKey(wish => new { wish.WorldId, wish.ParticipantId });
            entity.Property(wish => wish.WorldId).HasMaxLength(64);
            entity.Property(wish => wish.ParticipantId).HasMaxLength(64);
            entity.Property(wish => wish.Status).HasMaxLength(16);
        });

        modelBuilder.Entity<ChapterFinishRequestEntity>(entity =>
        {
            entity.HasKey(finish => finish.FinishRequestId);
            entity.Property(finish => finish.WorldId).HasMaxLength(64);
            entity.Property(finish => finish.RecapHash).HasMaxLength(64);
            entity.Property(finish => finish.RequestedByParticipantId).HasMaxLength(64);
            entity.Property(finish => finish.SecondAgreedByParticipantId).HasMaxLength(64);
            entity.Property(finish => finish.Status).HasMaxLength(16);
            entity.HasIndex(finish => finish.WorldId).IsUnique();
        });

        modelBuilder.Entity<ChapterKeepsakeEntity>(entity =>
        {
            entity.HasKey(keepsake => keepsake.KeepsakeId);
            entity.Property(keepsake => keepsake.WorldId).HasMaxLength(64);
            entity.Property(keepsake => keepsake.FinalStateHash).HasMaxLength(64);
            entity.Property(keepsake => keepsake.TitleRu).HasMaxLength(1000);
            entity.Property(keepsake => keepsake.TitleEn).HasMaxLength(1000);
            entity.Property(keepsake => keepsake.ThumbnailReference).HasMaxLength(512);
            entity.HasIndex(keepsake => keepsake.WorldId).IsUnique();
        });

        modelBuilder.Entity<OutboxEventEntity>(entity =>
        {
            entity.HasKey(outbox => outbox.EventId);
            entity.Property(outbox => outbox.WorldId).HasMaxLength(64);
            entity.Property(outbox => outbox.Type).HasMaxLength(32);
            entity.HasIndex(outbox => outbox.PublishedAtUtc);
            entity.HasIndex(outbox => new { outbox.PublishedAtUtc, outbox.OccurredAtUtc });
        });

        modelBuilder.Entity<IdempotencyEntity>(entity =>
        {
            entity.HasKey(idempotency => new { idempotency.WorldId, idempotency.Operation, idempotency.Key });
            entity.Property(idempotency => idempotency.WorldId).HasMaxLength(64);
            entity.Property(idempotency => idempotency.Operation).HasMaxLength(64);
            entity.Property(idempotency => idempotency.Key).HasMaxLength(128);
            entity.Property(idempotency => idempotency.Actor).HasMaxLength(32);
            entity.Property(idempotency => idempotency.RequestFingerprint).HasMaxLength(64);
        });

        modelBuilder.Entity<SyntheticPairInvitationEntity>(entity =>
        {
            entity.HasKey(invitation => invitation.InvitationId);
            entity.Property(invitation => invitation.InviterUserName).HasMaxLength(32);
            entity.Property(invitation => invitation.InviteeUserName).HasMaxLength(32);
            entity.Property(invitation => invitation.PairKey).HasMaxLength(65);
            entity.Property(invitation => invitation.TokenHash).HasMaxLength(64);
            entity.Property(invitation => invitation.Status).HasMaxLength(16);
            entity.Property(invitation => invitation.ScenarioDefinitionId).HasMaxLength(64);
            entity.Property(invitation => invitation.InviterPrivacyVersion).HasMaxLength(64);
            entity.Property(invitation => invitation.InviterLocale).HasMaxLength(2);
            entity.Property(invitation => invitation.InviteePrivacyVersion).HasMaxLength(64);
            entity.Property(invitation => invitation.InviteeLocale).HasMaxLength(2);
            entity.Property(invitation => invitation.CreatedWorldId).HasMaxLength(64);
            entity.HasIndex(invitation => invitation.TokenHash).IsUnique();
            entity.HasIndex(invitation => new
                {
                    invitation.PairKey,
                    invitation.ScenarioDefinitionId,
                    invitation.ScenarioDefinitionVersion,
                })
                .IsUnique()
                .HasFilter("\"Status\" = 'pending'");
            entity.HasOne<SyntheticUserEntity>()
                .WithMany()
                .HasForeignKey(invitation => invitation.InviterUserName)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SyntheticUserEntity>()
                .WithMany()
                .HasForeignKey(invitation => invitation.InviteeUserName)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<WorldEntity>()
                .WithMany()
                .HasForeignKey(invitation => invitation.CreatedWorldId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SyntheticUserEntity>(entity =>
        {
            entity.HasKey(user => user.UserName);
            entity.Property(user => user.UserName).HasMaxLength(32);
            entity.Property(user => user.DisplayNameRu).HasMaxLength(64);
            entity.Property(user => user.DisplayNameEn).HasMaxLength(64);
            entity.Property(user => user.Roles).HasMaxLength(64);
            entity.Property(user => user.WorldId).HasMaxLength(64);
        });

        modelBuilder.Entity<ChapterMessageEntity>(entity =>
        {
            entity.HasKey(message => message.MessageId);
            entity.Property(message => message.WorldId).HasMaxLength(64);
            entity.Property(message => message.SenderUserName).HasMaxLength(32);
            entity.Property(message => message.SenderParticipantId).HasMaxLength(64);
            entity.Property(message => message.Body).HasMaxLength(600);
            // The grain assigns seq as the authoritative order; the index keeps it unique per chapter.
            entity.HasIndex(message => new { message.WorldId, message.Seq }).IsUnique();
            entity.HasIndex(message => message.CreatedAtUtc);
            // Chapter deletion removes message content (FR-111).
            entity.HasOne<WorldEntity>()
                .WithMany()
                .HasForeignKey(message => message.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChapterReportEntity>(entity =>
        {
            entity.HasKey(report => report.ReportId);
            entity.Property(report => report.WorldId).HasMaxLength(64);
            entity.Property(report => report.ReporterUserName).HasMaxLength(32);
            entity.Property(report => report.ReporterParticipantId).HasMaxLength(64);
            entity.Property(report => report.ReasonCode).HasMaxLength(32);
            entity.Property(report => report.Status).HasMaxLength(16);
            entity.Property(report => report.DecisionNote).HasMaxLength(2000);
            entity.Property(report => report.ResolvedBy).HasMaxLength(32);
            entity.HasIndex(report => new { report.WorldId, report.CreatedAtUtc });
            entity.HasIndex(report => new { report.ReporterUserName, report.CreatedAtUtc });
            entity.HasIndex(report => report.Status);
            // No FK: chapter deletion keeps the minimal report record while message content is removed.
        });

        modelBuilder.Entity<OperatorAuditEntryEntity>(entity =>
        {
            entity.HasKey(entry => entry.AuditEntryId);
            entity.Property(entry => entry.ActorUserName).HasMaxLength(32);
            entity.Property(entry => entry.Action).HasMaxLength(64);
            entity.Property(entry => entry.SubjectId).HasMaxLength(64);
            entity.HasIndex(entry => new { entry.SubjectId, entry.CreatedAtUtc });
            entity.HasIndex(entry => entry.CreatedAtUtc);
        });

        modelBuilder.Entity<ScenarioSequenceEntity>(entity =>
        {
            entity.HasKey(sequence => new { sequence.SequenceId, sequence.Version });
            entity.Property(sequence => sequence.SequenceId).HasMaxLength(64);
            entity.Property(sequence => sequence.Status).HasMaxLength(16);
            entity.HasMany(sequence => sequence.Entries)
                .WithOne()
                .HasForeignKey(entry => new { entry.SequenceId, entry.SequenceVersion })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ScenarioSequenceEntryEntity>(entity =>
        {
            entity.HasKey(entry => new { entry.SequenceId, entry.SequenceVersion, entry.Position });
            entity.Property(entry => entry.SequenceId).HasMaxLength(64);
            entity.Property(entry => entry.ScenarioDefinitionId).HasMaxLength(64);
            entity.Property(entry => entry.SnapshotHash).HasMaxLength(64);
            entity.HasIndex(entry => new { entry.SequenceId, entry.SequenceVersion, entry.ScenarioDefinitionId })
                .IsUnique();
        });

        modelBuilder.Entity<PairTransitionEntity>(entity =>
        {
            // The primary key IS the (pairKey, fromChapterId, sequenceVersion) idempotency key (FR-201).
            entity.HasKey(transition => transition.TransitionKey);
            entity.Property(transition => transition.TransitionKey).HasMaxLength(256);
            entity.Property(transition => transition.PairKey).HasMaxLength(65);
            entity.Property(transition => transition.SequenceId).HasMaxLength(64);
            entity.Property(transition => transition.FromChapterId).HasMaxLength(64);
            entity.Property(transition => transition.FromScenarioDefinitionId).HasMaxLength(64);
            entity.Property(transition => transition.NextScenarioDefinitionId).HasMaxLength(64);
            entity.Property(transition => transition.ResultState).HasMaxLength(32);
            entity.HasIndex(transition => new { transition.PairKey, transition.CreatedAtUtc });
        });

        modelBuilder.Entity<PairProgressEntity>(entity =>
        {
            entity.HasKey(progress => progress.PairKey);
            entity.Property(progress => progress.PairKey).HasMaxLength(65);
            entity.Property(progress => progress.SequenceId).HasMaxLength(64);
            entity.Property(progress => progress.Status).HasMaxLength(16);
            entity.Property(progress => progress.CurrentChapterId).HasMaxLength(64);
        });

        modelBuilder.Entity<ReminderSettingsEntity>(entity =>
        {
            entity.HasKey(settings => settings.UserName);
            entity.Property(settings => settings.UserName).HasMaxLength(32);
            entity.Property(settings => settings.IanaTimeZone).HasMaxLength(64);
        });

        modelBuilder.Entity<ReminderScheduleEntity>(entity =>
        {
            entity.HasKey(schedule => schedule.ScheduleId);
            entity.Property(schedule => schedule.PairKey).HasMaxLength(65);
            entity.Property(schedule => schedule.ChapterId).HasMaxLength(64);
            entity.Property(schedule => schedule.PendingItemId).HasMaxLength(128);
            entity.Property(schedule => schedule.Kind).HasMaxLength(32);
            entity.Property(schedule => schedule.ParticipantUserName).HasMaxLength(32);
            entity.Property(schedule => schedule.State).HasMaxLength(16);
            entity.Property(schedule => schedule.SuppressionReason).HasMaxLength(32);
            // Idempotency key per (participant, pendingItem, kind): retries, replays and racing
            // scans can never create a second schedule for the same reminder (FR-206).
            entity.HasIndex(schedule => new
                    {
                        schedule.ParticipantUserName,
                        schedule.PendingItemId,
                        schedule.Kind,
                    })
                .IsUnique();
            entity.HasIndex(schedule => new { schedule.PairKey });
            entity.HasIndex(schedule => new { schedule.NextDueUtc, schedule.State });
        });

        modelBuilder.Entity<ReminderDeliveryEntity>(entity =>
        {
            entity.HasKey(delivery => delivery.DeliveryId);
            entity.Property(delivery => delivery.ParticipantUserName).HasMaxLength(32);
            entity.Property(delivery => delivery.PairKey).HasMaxLength(65);
            entity.Property(delivery => delivery.ChapterId).HasMaxLength(64);
            entity.Property(delivery => delivery.PendingItemId).HasMaxLength(128);
            entity.Property(delivery => delivery.Kind).HasMaxLength(32);
            entity.Property(delivery => delivery.MessageKey).HasMaxLength(64);
            entity.HasIndex(delivery => new
                    {
                        delivery.ParticipantUserName,
                        delivery.PendingItemId,
                        delivery.Kind,
                    })
                .IsUnique();
            entity.HasIndex(delivery => new { delivery.ParticipantUserName, delivery.CreatedAtUtc });
        });

        modelBuilder.Entity<ChapterFeedbackAnswerEntity>(entity =>
        {
            // #54 (FR-301): exactly one active answer per participant per chapter; resubmission
            // supersedes the previous row atomically.
            entity.HasKey(answer => answer.AnswerId);
            entity.Property(answer => answer.ChapterId).HasMaxLength(64);
            entity.Property(answer => answer.ParticipantRef).HasMaxLength(64);
            entity.Property(answer => answer.Choice).HasMaxLength(16);
            entity.Property(answer => answer.IdempotencyKey).HasMaxLength(128);
            entity.HasIndex(answer => new { answer.ChapterId, answer.ParticipantRef, answer.IdempotencyKey })
                .IsUnique();
            entity.HasIndex(answer => new { answer.ChapterId, answer.ParticipantRef })
                .IsUnique()
                .HasFilter("\"SupersededAtUtc\" IS NULL");
            entity.HasIndex(answer => new { answer.ChapterId, answer.SubmittedAtUtc });
            // No FK to worlds: deletion is an explicit retention path, never a cascade surprise.
        });

        modelBuilder.Entity<ProductEventEntity>(entity =>
        {
            // #54 (FR-305): retries and outbox replays collapse through the unique idempotency key.
            entity.HasKey(productEvent => productEvent.EventId);
            entity.Property(productEvent => productEvent.IdempotencyKey).HasMaxLength(128);
            entity.Property(productEvent => productEvent.ChapterId).HasMaxLength(64);
            entity.Property(productEvent => productEvent.EventName).HasMaxLength(64);
            entity.Property(productEvent => productEvent.ParticipantRef).HasMaxLength(64);
            entity.HasIndex(productEvent => productEvent.IdempotencyKey).IsUnique();
            entity.HasIndex(productEvent => new { productEvent.EventName, productEvent.OccurredDayUtc });
            entity.HasIndex(productEvent => productEvent.ChapterId);
        });
    }
}
