using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Infrastructure.Auth;
using Copcatan.Identity.Infrastructure.Endpoints;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Copcatan.Identity.Infrastructure;

public sealed class IdentityModule : IModule
{
    public string Name => "Identity";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext>(IdentityDbContext.Schema);
        services.AddOptions<GoogleAuthOptions>()
            .Bind(configuration.GetSection(GoogleAuthOptions.SectionName))
            .Validate(o => o.NonceLifetime > TimeSpan.Zero && o.NonceLifetime <= TimeSpan.FromMinutes(10), "GoogleAuth:NonceLifetime 0-10 dk olmalı.")
            .Validate<IHostEnvironment>(
                (o, env) => SecurityEnvironment.AllowsEphemeralKeys(env) || o.ClientIds.Any(id => !string.IsNullOrWhiteSpace(id)),
                "GoogleAuth:ClientIds tanımlı değil (Google Web client ID; docs/ucretli-kurulum.md).")
            .ValidateOnStart();
        services.AddHttpClient(GoogleOidcSigningKeyProvider.HttpClientName);
        services.AddSingleton<IGoogleSigningKeyProvider, GoogleOidcSigningKeyProvider>();
        services.AddSingleton<IGoogleIdTokenValidator, GoogleIdTokenValidator>();
        services.AddSingleton<AuthNonceStore>();
        services.AddSingleton<TokenIssuer>();
        services.AddScoped<AuthService>();
        services.AddOptions<Deletion.AccountPurgeOptions>()
            .Bind(configuration.GetSection(Deletion.AccountPurgeOptions.SectionName))
            .Validate(o => o.PurgeAfter >= TimeSpan.Zero && o.PurgeAfter <= TimeSpan.FromDays(29), "Identity:Deletion:PurgeAfter 0-29 gün olmalı (§8: 30 gün içinde).")
            .Validate(o => o.SweepInterval > TimeSpan.Zero && o.BatchSize is > 0 and <= 500, "Identity:Deletion ayarları geçersiz.")
            .ValidateOnStart();
        services.AddScoped<Deletion.AccountPurgeService>();
        services.AddScoped<Copcatan.BuildingBlocks.Accounts.IAccountDataExporter, Export.IdentityExporter>();
        services.AddHostedService<Deletion.AccountPurgeWorker>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => IdentityEndpoints.Map(endpoints);
}
