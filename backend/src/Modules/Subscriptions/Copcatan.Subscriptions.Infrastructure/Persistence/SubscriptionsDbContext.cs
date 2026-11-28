using Copcatan.BuildingBlocks.Messaging;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Subscriptions.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Subscriptions.Infrastructure.Persistence;

public sealed class SubscriptionsDbContext(DbContextOptions<SubscriptionsDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "subscriptions";

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<PurchaseEvent> PurchaseEvents => Set<PurchaseEvent>();

    public DbSet<CreditLedgerEntry> CreditLedger => Set<CreditLedgerEntry>();

    public DbSet<CreditBalance> CreditBalances => Set<CreditBalance>();

    public DbSet<CreditPurchase> CreditPurchases => Set<CreditPurchase>();

    public DbSet<WelcomeGrant> WelcomeGrants => Set<WelcomeGrant>();

    public DbSet<CreditAccount> CreditAccounts => Set<CreditAccount>();

    public DbSet<CreditDeviceLink> CreditDeviceLinks => Set<CreditDeviceLink>();

    public DbSet<CreditBlock> CreditBlocks => Set<CreditBlock>();

    /// <summary>Modül outbox'ı (ADR-057): RTDN işi bildirim kaydıyla aynı işlemde yazılır.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddOutboxMessages();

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

        modelBuilder.Entity<CreditLedgerEntry>(b =>
        {
            b.ToTable("CreditLedger");
            b.HasKey(x => x.Id);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(24).IsUnicode(false);
            b.Property(x => x.Reference).HasMaxLength(CreditLedgerEntry.ReferenceMaxLength).IsUnicode(false);
            b.HasIndex(x => new { x.UserId, x.Kind, x.Reference }).IsUnique();
            b.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        modelBuilder.Entity<CreditBalance>(b =>
        {
            b.ToTable("CreditBalances");
            b.HasKey(x => x.UserId);
        });

        modelBuilder.Entity<CreditPurchase>(b =>
        {
            b.ToTable("CreditPurchases");
            b.HasKey(x => x.Id);
            b.Property(x => x.ProductId).HasMaxLength(Subscription.ProductIdMaxLength).IsUnicode(false);
            b.Property(x => x.PurchaseTokenHash).HasMaxLength(Subscription.HashLength).IsFixedLength();
            b.Property(x => x.PurchaseTokenCiphertext).HasMaxLength(Subscription.CiphertextMaxLength);
            b.HasIndex(x => x.PurchaseTokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => x.State);
            b.Property(x => x.State).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        });

        modelBuilder.Entity<WelcomeGrant>(b =>
        {
            b.ToTable("WelcomeGrants");
            b.HasKey(x => x.Id);
            b.Property(x => x.SubjectIndex).HasMaxLength(32).IsFixedLength();
            b.Property(x => x.DeviceIndex).HasMaxLength(32).IsFixedLength();
            b.HasIndex(x => x.SubjectIndex).IsUnique();
            b.HasIndex(x => x.DeviceIndex).IsUnique();
        });

        modelBuilder.Entity<CreditAccount>(b =>
        {
            b.ToTable("CreditAccounts");
            b.HasKey(x => x.UserId);
            b.Property(x => x.SubjectIndex).HasMaxLength(32).IsFixedLength();
            b.HasIndex(x => x.SubjectIndex);
        });

        modelBuilder.Entity<CreditDeviceLink>(b =>
        {
            b.ToTable("CreditDeviceLinks");
            b.HasKey(x => new { x.UserId, x.DeviceIndex });
            b.Property(x => x.DeviceIndex).HasMaxLength(32).IsFixedLength();
            b.HasIndex(x => x.DeviceIndex);
        });

        modelBuilder.Entity<CreditBlock>(b =>
        {
            b.ToTable("CreditBlocks");
            b.HasKey(x => x.Index);
            b.Property(x => x.Index).HasMaxLength(32).IsFixedLength();
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
        });
    }
}
