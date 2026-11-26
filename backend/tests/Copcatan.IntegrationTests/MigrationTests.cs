using Copcatan.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

public sealed class MigrationTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tum_moduller_migrate_edildi_ve_model_ile_uyumlu()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var registrations = scope.ServiceProvider.GetServices<ModuleDbContextRegistration>().ToList();

        Assert.Equal(6, registrations.Count);
        foreach (var registration in registrations)
        {
            var context = (DbContext)scope.ServiceProvider.GetRequiredService(registration.ContextType);
            Assert.Empty(await context.Database.GetPendingMigrationsAsync(Ct));
            // Model değişip migration eklenmediyse burada yakalanır.
            Assert.False(context.Database.HasPendingModelChanges(), $"{registration.ContextType.Name} için yeni migration gerekli.");
        }
    }

    [Fact]
    public async Task Her_modul_kendi_semasinda()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<Copcatan.Usage.Infrastructure.Persistence.UsageDbContext>();

        var schemas = await context.Database
            .SqlQuery<string>($"SELECT name AS [Value] FROM sys.schemas")
            .ToListAsync(Ct);

        Assert.Superset(
            new HashSet<string>(["identity", "subscriptions", "suggestions", "usage", "consent", "platform"]),
            schemas.ToHashSet());
    }

    [Fact]
    public async Task Migrate_tekrar_calistirilinca_bir_sey_degistirmez()
    {
        var migrator = fixture.Factory.Services.GetRequiredService<DatabaseMigrator>();

        await migrator.MigrateAllAsync(Ct);
    }
}
