namespace Copcatan.Identity.Domain;

/// <summary>
/// Uygulama katmanında şifrelenmiş kolon değeri (PRODUCT_PROMPT §8): AES-256-GCM şifreli metin,
/// HMAC-SHA256 blind index (32 bayt) ve anahtar sürümü. Açık metin domain'e hiç girmez.
/// </summary>
public static class EncryptedField
{
    public const int BlindIndexLength = 32;
    public const int MaxCiphertextLength = 512;

    internal static void Validate(byte[] ciphertext, byte[] blindIndex, int keyVersion)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(blindIndex);
        if (ciphertext.Length is 0 or > MaxCiphertextLength)
        {
            throw new ArgumentException($"Şifreli metin 1-{MaxCiphertextLength} bayt olmalı.", nameof(ciphertext));
        }

        if (blindIndex.Length != BlindIndexLength)
        {
            throw new ArgumentException($"Blind index {BlindIndexLength} bayt olmalı.", nameof(blindIndex));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(keyVersion);
    }
}
