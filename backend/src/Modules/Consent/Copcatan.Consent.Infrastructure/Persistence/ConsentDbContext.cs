using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Consent.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Consent.Infrastructure.Persistence;

public sealed class ConsentDbContext(DbContextOptions<ConsentDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "consent";

    public DbSet<ConsentRecord> ConsentRecords => Set<ConsentRecord>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ConsentRecord>(b =>
        {
            b.ToTable("ConsentRecords");
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.PolicyVersion).HasMaxLength(ConsentRecord.PolicyVersionMaxLength).IsUnicode(false);
            b.HasIndex(x => new { x.UserId, x.Type });
            b.Ignore(x => x.IsActive);
        });
    }
}
