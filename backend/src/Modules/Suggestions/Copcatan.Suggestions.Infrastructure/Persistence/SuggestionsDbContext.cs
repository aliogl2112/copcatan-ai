using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Suggestions.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Suggestions.Infrastructure.Persistence;

public sealed class SuggestionsDbContext(DbContextOptions<SuggestionsDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "suggestions";

    public DbSet<Feedback> Feedback => Set<Feedback>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Feedback>(b =>
        {
            b.ToTable("Feedback");
            b.HasKey(x => x.Id);
            b.Property(x => x.Style).HasConversion<string>().HasMaxLength(16).IsUnicode(false);
            b.HasIndex(x => x.UserId);
        });
    }
}
