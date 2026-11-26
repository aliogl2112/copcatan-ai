using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Infrastructure.Auth;
using Copcatan.Identity.Infrastructure.Endpoints;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
            .ValidateOnStart();
        services.AddHttpClient(GoogleOidcSigningKeyProvider.HttpClientName);
        services.AddSingleton<IGoogleSigningKeyProvider, GoogleOidcSigningKeyProvider>();
        services.AddSingleton<IGoogleIdTokenValidator, GoogleIdTokenValidator>();
        services.AddSingleton<AuthNonceStore>();
        services.AddSingleton<TokenIssuer>();
        services.AddScoped<AuthService>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => IdentityEndpoints.Map(endpoints);
}
