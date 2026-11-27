using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Usage.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Usage.Infrastructure.Persistence;

public sealed class UsageDbContext(DbContextOptions<UsageDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "usage";

    public DbSet<UsageCounter> UsageCounters => Set<UsageCounter>();

    public DbSet<QuotaPool> QuotaPools => Set<QuotaPool>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UsageCounter>(b =>
        {
            b.ToTable("UsageCounters");
            b.HasKey(x => new { x.UserId, x.Day });
            b.Property(x => x.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<QuotaPool>(b =>
        {
            b.ToTable("QuotaPools");
            b.HasKey(x => x.PoolId);
            b.Property(x => x.PoolId).HasMaxLength(QuotaPool.PoolIdMaxLength).IsUnicode(false);
            b.HasIndex(x => x.UserId);
            b.HasIndex(x => x.EndsAt);
        });
    }
}
