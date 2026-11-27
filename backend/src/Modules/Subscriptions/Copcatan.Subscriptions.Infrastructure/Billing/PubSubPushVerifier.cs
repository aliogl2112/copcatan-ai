using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>Google OIDC imza anahtarları (Pub/Sub push JWT'si için). Testte yerel anahtarla değiştirilir.</summary>
public interface IPubSubSigningKeyProvider
{
    Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken);
}

internal sealed class GooglePubSubSigningKeyProvider(IHttpClientFactory httpClientFactory) : IPubSubSigningKeyProvider
{
    public const string HttpClientName = "google-oidc-pubsub";
    private const string MetadataAddress = "https://accounts.google.com/.well-known/openid-configuration";

    private readonly ConfigurationManager<OpenIdConnectConfiguration> _manager = new(
        MetadataAddress,
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever(httpClientFactory.CreateClient(HttpClientName)) { RequireHttps = true });

    public async Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (forceRefresh)
        {
            _manager.RequestRefresh();
        }

        var configuration = await _manager.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
        return [.. configuration.SigningKeys];
    }
}

/// <summary>
/// RTDN push isteğinin imzası (ADR-037): <c>Authorization: Bearer</c> Google imzalı OIDC JWT; <c>aud</c> = push aboneliği
/// audience'ı, <c>email</c> = yapılandırılmış servis hesabı ve doğrulanmış. Yapılandırma eksikse her istek reddedilir.
/// </summary>
public sealed class PubSubPushVerifier(IPubSubSigningKeyProvider keys, IOptionsMonitor<SubscriptionOptions> options)
{
    private const int MaxTokenLength = 4096;
    private static readonly string[] Issuers = ["https://accounts.google.com", "accounts.google.com"];
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public async Task<bool> VerifyAsync(string? authorization, CancellationToken cancellationToken)
    {
        var rtdn = options.CurrentValue.Rtdn;
        if (string.IsNullOrWhiteSpace(rtdn.Audience) || string.IsNullOrWhiteSpace(rtdn.ServiceAccountEmail)
            || authorization is null || !authorization.StartsWith("Bearer ", StringComparison.Ordinal))
        {
            return false;
        }

        var token = authorization["Bearer ".Length..].Trim();
        if (token.Length is 0 or > MaxTokenLength)
        {
            return false;
        }

        var result = await ValidateAsync(token, rtdn.Audience, await keys.GetKeysAsync(false, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            result = await ValidateAsync(token, rtdn.Audience, await keys.GetKeysAsync(true, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (!result.IsValid)
        {
            return false;
        }

        var claims = result.ClaimsIdentity;
        return string.Equals(claims.FindFirst("email")?.Value, rtdn.ServiceAccountEmail, StringComparison.OrdinalIgnoreCase)
            && string.Equals(claims.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private Task<TokenValidationResult> ValidateAsync(string token, string audience, IReadOnlyCollection<SecurityKey> signingKeys) =>
        _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuers = Issuers,
            ValidAudience = audience,
            IssuerSigningKeys = signingKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        });
}
