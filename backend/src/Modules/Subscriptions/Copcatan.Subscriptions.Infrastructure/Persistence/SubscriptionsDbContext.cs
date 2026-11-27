using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Subscriptions.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Subscriptions.Infrastructure.Persistence;

public sealed class SubscriptionsDbContext(DbContextOptions<SubscriptionsDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "subscriptions";

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<PurchaseEvent> PurchaseEvents => Set<PurchaseEvent>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Subscription>(b =>
        {
            b.ToTable("Subscriptions");
            b.HasKey(x => x.Id);
            b.Property(x => x.ProductId).HasMaxLength(Subscription.ProductIdMaxLength).IsUnicode(false);
            b.Property(x => x.BasePlanId).HasMaxLength(Subscription.ProductIdMaxLength).IsUnicode(false);
            b.Property(x => x.PurchaseTokenHash).HasMaxLength(Subscription.HashLength).IsFixedLength();
            b.Property(x => x.PurchaseTokenCiphertext).HasMaxLength(Subscription.CiphertextMaxLength);
            b.HasIndex(x => x.PurchaseTokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => new { x.AcknowledgedAt, x.StartedAt });
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PurchaseEvent>(b =>
        {
            b.ToTable("PurchaseEvents");
            b.HasKey(x => x.Id);
            b.Property(x => x.MessageId).HasMaxLength(PurchaseEvent.MessageIdMaxLength).IsUnicode(false);
            b.HasIndex(x => x.MessageId).IsUnique();
            b.Property(x => x.PurchaseTokenHash).HasMaxLength(Subscription.HashLength).IsFixedLength();
            b.HasIndex(x => x.PurchaseTokenHash);
        });
    }
}
