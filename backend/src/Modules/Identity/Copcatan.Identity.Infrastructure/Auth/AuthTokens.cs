using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Identity.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

namespace Copcatan.Identity.Infrastructure.Auth;

/// <summary>
/// Google girişinde kullanılan tek kullanımlık nonce (§7, §8 replay koruması). Sunucu üretir, Redis'te kısa
/// ömürle tutar; ID token'daki <c>nonce</c> bir kez tüketilir. Redis'te yalnızca özeti durur.
/// </summary>
internal sealed class AuthNonceStore(IConnectionMultiplexer redis, IOptions<GoogleAuthOptions> options)
{
    private const int NonceBytes = 32;
    private static readonly int EncodedLength = WebEncoders.Base64UrlEncode(new byte[NonceBytes]).Length;

    public TimeSpan Lifetime => options.Value.NonceLifetime;

    public async Task<string> IssueAsync(CancellationToken cancellationToken)
    {
        var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(NonceBytes));
        await redis.GetDatabase().StringSetAsync(Key(nonce), 1, Lifetime).WaitAsync(cancellationToken).ConfigureAwait(false);
        return nonce;
    }

    /// <summary>Nonce bizim ürettiğimiz, süresi dolmamış ve daha önce kullanılmamışsa <c>true</c>.</summary>
    public async Task<bool> TryConsumeAsync(string nonce, CancellationToken cancellationToken)
    {
        if (nonce.Length != EncodedLength)
        {
            return false;
        }

        var value = await redis.GetDatabase().StringGetDeleteAsync(Key(nonce)).WaitAsync(cancellationToken).ConfigureAwait(false);
        return value.HasValue;
    }

    private static string Key(string nonce) => "auth:nonce:" + WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(nonce)));
}

public sealed record IssuedTokens(string AccessToken, int ExpiresIn, string RefreshToken, int RefreshExpiresIn);

/// <summary>Access JWT (ES256, <c>kid</c>) ve dönen refresh token üretimi (§7, ADR-014).</summary>
internal sealed class TokenIssuer(JwtSigningKeyRing keyRing, IOptions<JwtOptions> options)
{
    private const int RefreshTokenBytes = 32;
    private static readonly int RefreshEncodedLength = WebEncoders.Base64UrlEncode(new byte[RefreshTokenBytes]).Length;
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public (IssuedTokens Tokens, RefreshToken Entity) Issue(Guid userId, Guid deviceId, Guid familyId, DateTimeOffset now)
    {
        var o = options.Value;
        var accessToken = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            TokenType = CopcatanClaims.TokenType,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + o.AccessTokenLifetime).UtcDateTime,
            SigningCredentials = keyRing.Active,
            Subject = new ClaimsIdentity(
            [
                new Claim(CopcatanClaims.Subject, userId.ToString()),
                new Claim(CopcatanClaims.DeviceId, deviceId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            ]),
        });

        var raw = RandomNumberGenerator.GetBytes(RefreshTokenBytes);
        var entity = RefreshToken.Issue(userId, deviceId, familyId, SHA256.HashData(raw), now, o.RefreshTokenLifetime);
        var tokens = new IssuedTokens(
            accessToken,
            (int)o.AccessTokenLifetime.TotalSeconds,
            WebEncoders.Base64UrlEncode(raw),
            (int)o.RefreshTokenLifetime.TotalSeconds);
        return (tokens, entity);
    }

    /// <summary>Refresh token'ın DB'deki özeti; biçim geçersizse <c>false</c>.</summary>
    public static bool TryHashRefreshToken(string? refreshToken, out byte[] hash)
    {
        hash = [];
        if (refreshToken is null || refreshToken.Length != RefreshEncodedLength)
        {
            return false;
        }

        try
        {
            hash = SHA256.HashData(WebEncoders.Base64UrlDecode(refreshToken));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
