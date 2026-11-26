using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Platform.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Platform.Infrastructure.Persistence;

public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "platform";

    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();

    public DbSet<AppConfigEntry> AppConfig => Set<AppConfigEntry>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AuditLogEntry>(b =>
        {
            // Tarihe göre partition F8'de (§5); kümelenmiş anahtar artan bigint, ekleme sıcak noktası kabul edildi.
            b.ToTable("AuditLogs");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).UseIdentityColumn();
            b.Property(x => x.EventType).HasMaxLength(AuditLogEntry.EventTypeMaxLength).IsUnicode(false);
            b.Property(x => x.Reason).HasMaxLength(AuditLogEntry.ReasonMaxLength).IsUnicode(false);
            b.Property(x => x.TraceId).HasMaxLength(AuditLogEntry.TraceIdMaxLength).IsUnicode(false);
            b.HasIndex(x => x.OccurredAt);
            b.HasIndex(x => new { x.UserId, x.OccurredAt });
        });

        modelBuilder.Entity<AppConfigEntry>(b =>
        {
            b.ToTable("AppConfig");
            b.HasKey(x => x.Key);
            b.Property(x => x.Key).HasMaxLength(AppConfigEntry.KeyMaxLength).IsUnicode(false);
            b.Property(x => x.Value).HasMaxLength(AppConfigEntry.ValueMaxLength);
            b.Property(x => x.RowVersion).IsRowVersion();
        });
    }
}
