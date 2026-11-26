using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Usage.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Usage.Infrastructure.Persistence;

public sealed class UsageDbContext(DbContextOptions<UsageDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "usage";

    public DbSet<UsageCounter> UsageCounters => Set<UsageCounter>();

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
    }
}
