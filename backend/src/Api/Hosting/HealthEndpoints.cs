using Copcatan.BuildingBlocks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Copcatan.Api.Hosting;

/// <summary>
/// <c>/health/live</c>: süreç ayakta (bağımlılık kontrolü yok).
/// <c>/health/ready</c>: veritabanı dahil bağımlılıklar hazır. Yanıtta ayrıntı yok, yalnızca durum.
/// </summary>
internal static class HealthEndpoints
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public static IEndpointRouteBuilder MapCopcatanHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(HealthTags.Ready),
        }).AllowAnonymous();
        return endpoints;
    }
}
