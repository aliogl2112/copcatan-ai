using Microsoft.EntityFrameworkCore;

namespace Copcatan.BuildingBlocks.Persistence;

/// <summary>Modül DbContext'lerinin tabanı: her modül kendi SQL şemasında çalışır (ADR-009).</summary>
public abstract class ModuleDbContext(DbContextOptions options) : DbContext(options)
{
    /// <summary>Modülün SQL şeması (ör. "identity").</summary>
    protected abstract string SchemaName { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);
    }
}
