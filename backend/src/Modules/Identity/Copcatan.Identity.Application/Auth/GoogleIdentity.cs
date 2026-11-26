namespace Copcatan.Identity.Application.Auth;

/// <summary>Doğrulanmış Google ID token'ından alınan değerler. E-posta yalnızca doğrulanmışsa dolu.</summary>
public sealed record GoogleIdentity(string Subject, string? Email, string? Nonce);

/// <summary>Google ID token doğrulaması (§7): imza, iss, aud (Web client ID), exp. Nonce ayrıca tüketilir.</summary>
public interface IGoogleIdTokenValidator
{
    /// <summary>Geçersizse <c>null</c>; neden loglanmaz (token içeriği sızmasın).</summary>
    Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken cancellationToken);
}

/// <summary>İstemciye dönen sabit hata kodları (problem+json <c>code</c>).</summary>
public static class AuthErrors
{
    public const string InvalidRequest = "invalid_request";
    public const string InvalidIdToken = "invalid_id_token";
    public const string InvalidNonce = "invalid_nonce";
    public const string AgeRestricted = "age_restricted";
    public const string AccountDeletionPending = "account_deletion_pending";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string NotFound = "not_found";
}

/// <summary>Kolon şifreleme amaçları (AAD ve blind index anahtarına girer; değiştirilemez).</summary>
public static class IdentityCryptoPurposes
{
    public const string Email = "identity.users.email";
    public const string DeviceIdentifier = "identity.devices.identifier";
    public const string GoogleSubject = "identity.age_gate.google_subject";
}
