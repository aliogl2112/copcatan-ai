using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options)
{
    public const string Schema = "identity";

    public DbSet<User> Users => Set<User>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AgeGateLock> AgeGateLocks => Set<AgeGateLock>();

    protected override string SchemaName => Schema;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(b =>
        {
            b.ToTable("Users");
            b.HasKey(x => x.Id);
            b.Property(x => x.GoogleSubject).HasMaxLength(User.GoogleSubjectMaxLength).IsUnicode(false);
            b.HasIndex(x => x.GoogleSubject).IsUnique();
            b.Property(x => x.EmailCiphertext).HasMaxLength(EncryptedField.MaxCiphertextLength);
            b.Property(x => x.EmailBlindIndex).HasMaxLength(EncryptedField.BlindIndexLength).IsFixedLength();
            b.HasIndex(x => x.EmailBlindIndex);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.Property(x => x.TermsVersion).HasMaxLength(User.TermsVersionMaxLength).IsUnicode(false);
            b.Property(x => x.PreferredLanguage).HasMaxLength(User.PreferenceMaxLength).IsUnicode(false);
            b.Property(x => x.ThemePreference).HasMaxLength(User.PreferenceMaxLength).IsUnicode(false);
        });

        modelBuilder.Entity<AgeGateLock>(b =>
        {
            b.ToTable("AgeGateLocks");
            b.HasKey(x => x.Id);
            b.Property(x => x.BlindIndex).HasMaxLength(EncryptedField.BlindIndexLength).IsFixedLength();
            b.HasIndex(x => new { x.Kind, x.BlindIndex }).IsUnique();
        });

        modelBuilder.Entity<Device>(b =>
        {
            b.ToTable("Devices");
            b.HasKey(x => x.Id);
            b.Property(x => x.IdentifierCiphertext).HasMaxLength(EncryptedField.MaxCiphertextLength);
            b.Property(x => x.IdentifierBlindIndex).HasMaxLength(EncryptedField.BlindIndexLength).IsFixedLength();
            b.HasIndex(x => new { x.UserId, x.IdentifierBlindIndex }).IsUnique();
            b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.ToTable("RefreshTokens");
            b.HasKey(x => x.Id);
            b.Property(x => x.TokenHash).HasMaxLength(RefreshToken.HashLength).IsFixedLength();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.FamilyId);
            b.HasIndex(x => x.UserId);
            b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // SQL Server çoklu cascade yolunu reddeder: cihaz silinmeden önce token'ları uygulama iptal eder.
            b.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
