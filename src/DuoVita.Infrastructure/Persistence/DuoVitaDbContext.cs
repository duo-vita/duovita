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

    public DbSet<SyntheticUserEntity> SyntheticUsers => Set<SyntheticUserEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorldEntity>(entity =>
        {
            entity.HasKey(world => world.WorldId);
            entity.Property(world => world.WorldId).HasMaxLength(64);
            entity.Property(world => world.Currency).HasMaxLength(3);
            entity.Property(world => world.Version).IsConcurrencyToken();
            entity.HasMany(world => world.Participants)
                .WithOne()
                .HasForeignKey(participant => participant.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(world => world.Inventory)
                .WithOne()
                .HasForeignKey(item => item.WorldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorldParticipantEntity>(entity =>
        {
            entity.HasKey(participant => new { participant.WorldId, participant.UserName });
            entity.Property(participant => participant.WorldId).HasMaxLength(64);
            entity.Property(participant => participant.UserName).HasMaxLength(32);
            entity.Property(participant => participant.DisplayNameRu).HasMaxLength(64);
            entity.Property(participant => participant.DisplayNameEn).HasMaxLength(64);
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
            entity.HasIndex(purchase => new { purchase.WorldId, purchase.CreatedAtUtc });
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
            entity.Property(idempotency => idempotency.Operation).HasMaxLength(16);
            entity.Property(idempotency => idempotency.Key).HasMaxLength(128);
            entity.Property(idempotency => idempotency.Actor).HasMaxLength(32);
            entity.Property(idempotency => idempotency.RequestFingerprint).HasMaxLength(64);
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
