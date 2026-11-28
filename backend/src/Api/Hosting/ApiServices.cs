using Copcatan.BuildingBlocks.Caching;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Http;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;

namespace Copcatan.Api.Hosting;

/// <summary>
/// API servis kayıtları. Program ve açılış doğrulama testleri aynı kaydı kullanır: üretimde zorunlu ayar eksikse
/// <c>ValidateOnStart</c> uygulamayı net mesajla durdurur (ADR-059, <c>docs/ucretli-kurulum.md</c>).
/// </summary>
internal static class ApiServices
{
    public static IServiceCollection AddCopcatanApiServices(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddProblemDetails();
        services.AddCopcatanBadRequestHandling();
        services.AddOpenApi();
        services.AddCopcatanForwardedHeaders(configuration);
        services.AddCopcatanDatabase(configuration);
        services.AddCopcatanRedis(configuration);
        services.AddCopcatanFieldEncryption(configuration, environment);
        services.AddCopcatanAuthentication(configuration, environment);
        services.AddCopcatanRateLimiting(configuration);
        services.AddCopcatanPlayIntegrity(configuration, environment);
        services.AddCopcatanEnvelope(configuration, environment);
        services.AddCopcatanCredits(configuration, environment);
        foreach (var module in ModuleCatalog.All)
        {
            module.Register(services, configuration);
        }

        return services;
    }
}
