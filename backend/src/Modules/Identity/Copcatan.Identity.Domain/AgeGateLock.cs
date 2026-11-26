namespace Copcatan.Identity.Domain;

public enum AgeGateLockKind
{
    Device = 1,
    GoogleAccount = 2,
}

/// <summary>
/// 18 altı beyanından sonra tekrar deneme kilidi (§4.6: aynı cihaz ve aynı Google hesabı, sunucu tarafı).
/// Hesap oluşturulmaz; yalnızca tanımlayıcının HMAC blind index'i tutulur, açık değer veya doğum tarihi yok.
/// </summary>
public sealed class AgeGateLock
{
    private AgeGateLock()
    {
    }

    public Guid Id { get; private set; }

    public AgeGateLockKind Kind { get; private set; }

    public byte[] BlindIndex { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public static AgeGateLock Create(AgeGateLockKind kind, byte[] blindIndex, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(blindIndex);
        if (blindIndex.Length != EncryptedField.BlindIndexLength)
        {
            throw new ArgumentException($"Blind index {EncryptedField.BlindIndexLength} bayt olmalı.", nameof(blindIndex));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        return new AgeGateLock { Kind = kind, BlindIndex = blindIndex, CreatedAt = now };
    }
}
