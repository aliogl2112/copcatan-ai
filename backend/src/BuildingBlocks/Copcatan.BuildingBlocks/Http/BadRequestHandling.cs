using Copcatan.BuildingBlocks.Security;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.BuildingBlocks.Http;

/// <summary>
/// İstek bağlama/okuma hataları (bozuk JSON, yanlış tip, aşırı büyük gövde) 500 değil, istemci hatası olarak döner
/// (ADR-058). Bağlama her ortamda istisna fırlatır; tek işleyici problem+json <c>invalid_request</c> yazar.
/// İstisna metni yanıta girmez.
/// </summary>
public static class BadRequestHandling
{
    public const string InvalidRequestCode = "invalid_request";

    public static IServiceCollection AddCopcatanBadRequestHandling(this IServiceCollection services)
    {
        // Development'ta varsayılan true, diğerlerinde false: ortamlar arası aynı davranış için sabitlenir.
        services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        services.AddExceptionHandler<BadHttpRequestExceptionHandler>();
        return services;
    }
}

internal sealed class BadHttpRequestExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException bad || httpContext.Response.HasStarted)
        {
            return false;
        }

        var status = bad.StatusCode is >= 400 and < 500 ? bad.StatusCode : StatusCodes.Status400BadRequest;
        await ApiProblem.WriteAsync(httpContext, status, BadRequestHandling.InvalidRequestCode).ConfigureAwait(false);
        return true;
    }
}
