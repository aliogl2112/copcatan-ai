using System.Security.Claims;
using Copcatan.BuildingBlocks.Auditing;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.BuildingBlocks.Security.Tokens;

public static class CopcatanClaims
{
    public const string Subject = "sub";
    public const string DeviceId = "did";
    public const string TokenType = "at+jwt";
}

public static class AuthorizationPolicies
{
    /// <summary>Girişli, cihaza bağlı kullanıcı. Varsayılan ve fallback politika: açıkça izin verilmeyen her uç bunu ister.</summary>
    public const string User = "user";
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal principal) => ReadGuid(principal, CopcatanClaims.Subject);

    public static Guid GetDeviceId(this ClaimsPrincipal principal) => ReadGuid(principal, CopcatanClaims.DeviceId);

    private static Guid ReadGuid(ClaimsPrincipal principal, string type)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return Guid.TryParse(principal.FindFirstValue(type), out var id) && id != Guid.Empty
            ? id
            : throw new InvalidOperationException($"'{type}' claim'i yok; uç yetkilendirilmemiş olabilir.");
    }
}

public static class AuthenticationSetup
{
    /// <summary>JWT doğrulama + varsayılan-reddet yetkilendirme (§7, ADR-014).</summary>
    public static IServiceCollection AddCopcatanAuthentication(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var allowEphemeral = Cryptography.SecurityEnvironment.AllowsEphemeralKeys(environment);
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.AccessTokenLifetime >= JwtOptions.MinAccessTokenLifetime && o.AccessTokenLifetime <= JwtOptions.MaxAccessTokenLifetime,
                "Jwt:AccessTokenLifetime 10-15 dakika olmalı.")
            .Validate(o => o.RefreshTokenLifetime > TimeSpan.Zero && o.RefreshTokenLifetime <= TimeSpan.FromDays(90), "Jwt:RefreshTokenLifetime 0-90 gün olmalı.")
            .Validate(o => allowEphemeral || o.SigningKeys.Count > 0, "Jwt:SigningKeys tanımlı değil.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Issuer ve Jwt:Audience zorunlu.")
            .ValidateOnStart();
        services.AddSingleton<JwtSigningKeyRing>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtSigningKeyRing, IOptions<JwtOptions>>((bearer, ring, jwt) =>
            {
                bearer.MapInboundClaims = false;
                bearer.RequireHttpsMetadata = true;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudience = jwt.Value.Audience,
                    ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                    ValidTypes = [CopcatanClaims.TokenType],
                    IssuerSigningKeyResolver = (_, _, kid, _) => ring.Resolve(kid),
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = CopcatanClaims.Subject,
                };
                bearer.Events = new JwtBearerEvents
                {
                    // Token metni loglanmaz/denetlenmez; yalnızca olay türü.
                    OnAuthenticationFailed = context => context.HttpContext.RequestServices.GetRequiredService<IAuditLog>()
                        .WriteAsync(new AuditEvent(AuditEventTypes.AccessTokenInvalid, AuditOutcome.Failure, Reason: "invalid_access_token"), context.HttpContext.RequestAborted),
                };
            });

        var userPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(c =>
                Guid.TryParse(c.User.FindFirstValue(CopcatanClaims.Subject), out var sub) && sub != Guid.Empty
                && Guid.TryParse(c.User.FindFirstValue(CopcatanClaims.DeviceId), out var did) && did != Guid.Empty)
            .Build();
        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.User, userPolicy)
            .SetDefaultPolicy(userPolicy)
            .SetFallbackPolicy(userPolicy);
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuditingAuthorizationResultHandler>();
        return services;
    }
}

/// <summary>403 sonuçlarını PII'siz denetim kaydına yazar; davranış varsayılanla aynıdır.</summary>
internal sealed class AuditingAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _inner = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            Guid? userId = Guid.TryParse(context.User.FindFirstValue(CopcatanClaims.Subject), out var id) ? id : null;
            await context.RequestServices.GetRequiredService<IAuditLog>()
                .WriteAsync(new AuditEvent(AuditEventTypes.AuthorizationDenied, AuditOutcome.Failure, userId, Reason: "forbidden"), context.RequestAborted)
                .ConfigureAwait(false);
        }

        await _inner.HandleAsync(next, context, policy, authorizeResult).ConfigureAwait(false);
    }
}
