namespace Copcatan.Identity.Domain;

/// <summary>
/// Dönen (rotating) refresh token (§7). Yalnızca SHA-256 özeti saklanır; cihaza bağlıdır.
/// Aynı ailede tüketilmiş bir token yeniden kullanılırsa tüm aile iptal edilir.
/// </summary>
public sealed class RefreshToken
{
    public const int HashLength = 32;

    private RefreshToken()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid DeviceId { get; private set; }

    public Guid FamilyId { get; private set; }

    public byte[] TokenHash { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static RefreshToken Issue(
        Guid userId, Guid deviceId, Guid familyId, byte[] tokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        if (tokenHash.Length != HashLength)
        {
            throw new ArgumentException($"Token özeti {HashLength} bayt olmalı.", nameof(tokenHash));
        }

        if (userId == Guid.Empty || deviceId == Guid.Empty || familyId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı, cihaz ve aile kimlikleri boş olamaz.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        return new RefreshToken
        {
            UserId = userId,
            DeviceId = deviceId,
            FamilyId = familyId,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = now + lifetime,
        };
    }

    public bool IsActive(DateTimeOffset now) => ConsumedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>Rotasyonda tüketir. Zaten tüketilmişse <c>false</c> döner: yeniden kullanım, aile iptal edilmeli.</summary>
    public bool TryConsume(DateTimeOffset now)
    {
        if (!IsActive(now))
        {
            return false;
        }

        ConsumedAt = now;
        return true;
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
