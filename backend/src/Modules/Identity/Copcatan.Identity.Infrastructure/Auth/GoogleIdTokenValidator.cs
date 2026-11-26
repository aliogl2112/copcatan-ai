using Copcatan.Identity.Application.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.Identity.Infrastructure.Auth;

public sealed class GoogleAuthOptions
{
    public const string SectionName = "GoogleAuth";

    /// <summary>Kabul edilen <c>aud</c> değerleri: Web client ID (Credential Manager <c>serverClientId</c>).</summary>
    public IList<string> ClientIds { get; } = [];

    public TimeSpan NonceLifetime { get; set; } = TimeSpan.FromMinutes(5);
}

/// <summary>Google imza anahtarları (JWKS). Testte yerel anahtarla değiştirilir.</summary>
public interface IGoogleSigningKeyProvider
{
    Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken);
}

/// <summary>OIDC discovery + JWKS; ConfigurationManager önbelleğe alır ve periyodik yeniler.</summary>
internal sealed class GoogleOidcSigningKeyProvider(IHttpClientFactory httpClientFactory) : IGoogleSigningKeyProvider
{
    public const string HttpClientName = "google-oidc";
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

internal sealed class GoogleIdTokenValidator(IGoogleSigningKeyProvider keys, IOptions<GoogleAuthOptions> options) : IGoogleIdTokenValidator
{
    public const int MaxIdTokenLength = 4096;
    private static readonly string[] Issuers = ["https://accounts.google.com", "accounts.google.com"];
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public async Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(idToken) || idToken.Length > MaxIdTokenLength || options.Value.ClientIds.Count == 0)
        {
            return null;
        }

        var result = await ValidateWithAsync(idToken, await keys.GetKeysAsync(false, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // Google anahtarı döndürdüyse bir kez yenile.
            result = await ValidateWithAsync(idToken, await keys.GetKeysAsync(true, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (!result.IsValid)
        {
            return null;
        }

        var claims = result.ClaimsIdentity;
        var subject = claims.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(subject) || subject.Length > Domain.User.GoogleSubjectMaxLength)
        {
            return null;
        }

        var emailVerified = string.Equals(claims.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        return new GoogleIdentity(subject, emailVerified ? claims.FindFirst("email")?.Value : null, claims.FindFirst("nonce")?.Value);
    }

    private Task<TokenValidationResult> ValidateWithAsync(string idToken, IReadOnlyCollection<SecurityKey> signingKeys) =>
        _handler.ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidIssuers = Issuers,
            ValidAudiences = options.Value.ClientIds,
            IssuerSigningKeys = signingKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        });
}
