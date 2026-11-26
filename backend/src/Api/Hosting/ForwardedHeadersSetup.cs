using Microsoft.AspNetCore.HttpOverrides;

namespace Copcatan.Api.Hosting;

/// <summary>
/// Ters vekil (Front Door → Container Apps ingress) arkasında istemci IP'si: IP bazlı rate limit için gerekli.
/// Varsayılan kapalı; yalnızca vekil arkasında <c>Network:TrustForwardedHeaders=true</c> ile açılır ve
/// sağdan <c>Network:ForwardLimit</c> kadar atlama okunur (istemcinin yazdığı soldaki değerlere güvenilmez).
/// </summary>
internal static class ForwardedHeadersSetup
{
    public static IServiceCollection AddCopcatanForwardedHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        var trust = configuration.GetValue<bool>("Network:TrustForwardedHeaders");
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = trust ? ForwardedHeaders.XForwardedFor : ForwardedHeaders.None;
            o.ForwardLimit = configuration.GetValue("Network:ForwardLimit", 1);
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });
        return services;
    }

    public static IApplicationBuilder UseCopcatanForwardedHeaders(this IApplicationBuilder app) => app.UseForwardedHeaders();
}
