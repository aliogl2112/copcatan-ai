using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.BuildingBlocks.Usage;
using Copcatan.Usage.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Usage.Infrastructure;

public sealed class UsageModule : IModule
{
    public string Name => "Usage";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<UsageDbContext>(UsageDbContext.Schema);
        services.AddOptions<UsageQuotaOptions>()
            .Bind(configuration.GetSection(UsageQuotaOptions.SectionName))
            .Validate(o => o.RefinesPerAnalysis is > 0 and <= 100 && o.AlertDailyAnalyses >= 0, "Usage ayarları geçersiz.")
            .ValidateOnStart();
        services.AddSingleton<IUsageQuota, UsageQuota>();
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataEraser, Persistence.UsageEraser>();
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataExporter, Persistence.UsageExporter>();
    }
}
