namespace Copcatan.Identity.Domain;

/// <summary>Kullanıcının cihazı. Cihaz tanımlayıcısı şifreli + blind index olarak tutulur (§8).</summary>
public sealed class Device
{
    private Device()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public byte[] IdentifierCiphertext { get; private set; } = [];

    public byte[] IdentifierBlindIndex { get; private set; } = [];

    public int IdentifierKeyVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static Device Register(Guid userId, byte[] ciphertext, byte[] blindIndex, int keyVersion, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        EncryptedField.Validate(ciphertext, blindIndex, keyVersion);
        return new Device
        {
            UserId = userId,
            IdentifierCiphertext = ciphertext,
            IdentifierBlindIndex = blindIndex,
            IdentifierKeyVersion = keyVersion,
            CreatedAt = now,
            LastSeenAt = now,
        };
    }

    public void Touch(DateTimeOffset now)
    {
        if (now > LastSeenAt)
        {
            LastSeenAt = now;
        }
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    /// <summary>Kaldırılmış cihazdan yeniden giriş: aynı kayıt tekrar etkinleşir (eski token'lar iptal kalır).</summary>
    public void Reactivate(DateTimeOffset now)
    {
        RevokedAt = null;
        Touch(now);
    }
}
