using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;

namespace Copcatan.BuildingBlocks.Http;

public sealed record RequestSizeLimitMetadata(long? MaxRequestBodySize) : IRequestSizeLimitMetadata;

/// <summary>
/// Kestrel varsayılan gövde limiti küçüktür (256 KB); görsel ucu kendi limitini (§8: görsel ≤ 2 MB, zarfla ≤ 3 MB)
/// uç metadata'sıyla açar. Gövdeyi okuyan ara katmanlardan (Play Integrity) önce çalışmalıdır.
/// </summary>
public static class RequestSizeLimits
{
    public static TBuilder WithBodySizeLimit<TBuilder>(this TBuilder builder, long bytes)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(new RequestSizeLimitMetadata(bytes));
        return builder;
    }

    public static IApplicationBuilder UseCopcatanRequestSizeLimits(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is not null && feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = limit.MaxRequestBodySize;
        }

        await next(context).ConfigureAwait(false);
    });
}
