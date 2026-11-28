using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Consent.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Consent.Infrastructure;

public sealed class ConsentModule : IModule
{
    public string Name => "Consent";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<ConsentDbContext>(ConsentDbContext.Schema);
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataEraser, ConsentEraser>();
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataExporter, ConsentExporter>();
        services.AddOptions<ConsentOptions>()
            .Bind(configuration.GetSection(ConsentOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.RequiredVersion) && o.RequiredVersion.Length <= Domain.ConsentRecord.PolicyVersionMaxLength, "Consent:RequiredVersion geçersiz.")
            .ValidateOnStart();
        services.AddScoped<ConsentService>();
        services.AddScoped<Copcatan.BuildingBlocks.Consent.IConsentGate>(sp => sp.GetRequiredService<ConsentService>());
    }

    public void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder endpoints) => Endpoints.ConsentEndpoints.Map(endpoints);
}
