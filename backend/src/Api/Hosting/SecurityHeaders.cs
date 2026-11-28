namespace Copcatan.Api.Hosting;

/// <summary>Her yanıta güvenlik başlıkları (§8). API yalnızca JSON döner; CORS kapalı (eklenmedi).</summary>
internal static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            headers["Referrer-Policy"] = "no-referrer";
            // Yanıtlar başka kökenlerce gömülemez (ZAP 90004, ADR-045); mobil istemci tarayıcı değil, etkilenmez.
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
            headers.CacheControl = "no-store";
            return next(context);
        });
}
