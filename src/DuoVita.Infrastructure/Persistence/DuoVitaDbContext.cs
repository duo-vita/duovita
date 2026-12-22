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
    }
}
