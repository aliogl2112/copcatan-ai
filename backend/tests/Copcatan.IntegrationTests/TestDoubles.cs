using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Copcatan.Api.Observability;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.Identity.Infrastructure.Auth;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Copcatan.IntegrationTests;

/// <summary>Google yerine test RSA anahtarıyla imzalanmış ID token'lar.</summary>
public static class TestGoogle
{
    public const string ClientId = "test-web-client.apps.googleusercontent.com";
    public const string Issuer = "https://accounts.google.com";

    public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "google-test-1" };

    public static string IdToken(
        string subject,
        string? nonce,
        string? email = null,
        bool emailVerified = true,
        string audience = ClientId,
        string issuer = Issuer,
        TimeSpan? expiresIn = null,
        SecurityKey? key = null)
    {
        var now = DateTime.UtcNow;
        var expires = now + (expiresIn ?? TimeSpan.FromMinutes(5));
        var claims = new List<Claim> { new("sub", subject) };
        if (nonce is not null)
        {
            claims.Add(new Claim("nonce", nonce));
        }

        if (email is not null)
        {
            claims.Add(new Claim("email", email));
            claims.Add(new Claim("email_verified", emailVerified ? "true" : "false", ClaimValueTypes.Boolean));
        }

        var issued = expires < now ? expires.AddMinutes(-10) : now.AddMinutes(-1);
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = issued,
            NotBefore = issued,
            Expires = expires,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }

    public sealed class KeyProvider : IGoogleSigningKeyProvider
    {
        public Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<SecurityKey>>([SigningKey]);
    }
}

/// <summary>
/// Sahte Play Integrity: token <c>"{kip}:{requestHash}"</c> biçiminde. <c>ok</c> geçerli verdict,
/// <c>rooted</c> cihaz bütünlüğü yok, <c>stale</c> eski zaman damgası; diğer her şey çözülemez.
/// </summary>
public sealed class FakePlayIntegrityClient : IPlayIntegrityClient
{
    public const string PackageName = "ai.copcatan.app";

    public Task<IntegrityVerdict?> DecodeAsync(string integrityToken, CancellationToken cancellationToken)
    {
        var parts = integrityToken.Split(':', 3);
        if (parts.Length < 2)
        {
            return Task.FromResult<IntegrityVerdict?>(null);
        }

        var now = DateTimeOffset.UtcNow;
        IntegrityVerdict? verdict = parts[0] switch
        {
            "ok" => new(PackageName, parts[1], now.ToUnixTimeMilliseconds(), "PLAY_RECOGNIZED", ["MEETS_DEVICE_INTEGRITY"], "LICENSED"),
            "rooted" => new(PackageName, parts[1], now.ToUnixTimeMilliseconds(), "PLAY_RECOGNIZED", [], "LICENSED"),
            "stale" => new(PackageName, parts[1], now.AddMinutes(-30).ToUnixTimeMilliseconds(), "PLAY_RECOGNIZED", ["MEETS_DEVICE_INTEGRITY"], "LICENSED"),
            _ => null,
        };
        return Task.FromResult(verdict);
    }
}

/// <summary>Logları üretimdeki biçimlendiriciyle (redaksiyon dahil) belleğe yazar.</summary>
public sealed class LogCapture : ILogEventSink, IDisposable
{
    private readonly RedactingFormatter _formatter = new(new RenderedCompactJsonFormatter());
    private readonly StringWriter _output = new(CultureInfo.InvariantCulture);
    private readonly Lock _gate = new();

    public string Text
    {
        get
        {
            lock (_gate)
            {
                return _output.ToString();
            }
        }
    }

    public void Dispose() => _output.Dispose();

    public void Emit(LogEvent logEvent)
    {
        lock (_gate)
        {
            _formatter.Format(logEvent, _output);
        }
    }
}
