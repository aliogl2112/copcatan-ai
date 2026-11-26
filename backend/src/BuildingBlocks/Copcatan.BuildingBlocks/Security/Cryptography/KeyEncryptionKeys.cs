using System.Security.Cryptography;
using Azure.Core;
using Azure.Security.KeyVault.Keys.Cryptography;

namespace Copcatan.BuildingBlocks.Security.Cryptography;

/// <summary>
/// Zarf şifrelemede KEK (anahtar şifreleme anahtarı). DEK'ler yalnızca bununla sarılmış hâlde
/// yapılandırmada durur; açılmış DEK yalnızca bellektedir (ADR-013).
/// </summary>
public interface IKeyEncryptionKey
{
    Task<byte[]> WrapAsync(byte[] key, CancellationToken cancellationToken);

    Task<byte[]> UnwrapAsync(byte[] wrappedKey, CancellationToken cancellationToken);
}

/// <summary>Üretim: Key Vault anahtarı (RSA-OAEP-256), managed identity ile. Anahtar Key Vault'tan çıkmaz.</summary>
internal sealed class KeyVaultKeyEncryptionKey(CryptographyClient client) : IKeyEncryptionKey
{
    public KeyVaultKeyEncryptionKey(Uri keyId, TokenCredential credential)
        : this(new CryptographyClient(keyId, credential))
    {
    }

    public async Task<byte[]> WrapAsync(byte[] key, CancellationToken cancellationToken) =>
        (await client.WrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, key, cancellationToken).ConfigureAwait(false)).EncryptedKey;

    public async Task<byte[]> UnwrapAsync(byte[] wrappedKey, CancellationToken cancellationToken) =>
        (await client.UnwrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, wrappedKey, cancellationToken).ConfigureAwait(false)).Key;
}

/// <summary>Yerel/test: KEK yapılandırmadan (user-secrets) gelir; AES-256-GCM ile sarar. Üretimde kullanılmaz.</summary>
internal sealed class LocalKeyEncryptionKey : IKeyEncryptionKey
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly byte[] Aad = "copcatan.kek.v1"u8.ToArray();
    private readonly byte[] _kek;

    public LocalKeyEncryptionKey(byte[] kek)
    {
        ArgumentNullException.ThrowIfNull(kek);
        if (kek.Length != 32)
        {
            throw new ArgumentException("KEK 32 bayt olmalı.", nameof(kek));
        }

        _kek = kek;
    }

    public Task<byte[]> WrapAsync(byte[] key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var output = new byte[NonceSize + key.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_kek, TagSize);
        aes.Encrypt(nonce, key, output.AsSpan(NonceSize, key.Length), output.AsSpan(NonceSize + key.Length), Aad);
        return Task.FromResult(output);
    }

    public Task<byte[]> UnwrapAsync(byte[] wrappedKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wrappedKey);
        if (wrappedKey.Length <= NonceSize + TagSize)
        {
            throw new CryptographicException("Sarılmış anahtar geçersiz.");
        }

        var length = wrappedKey.Length - NonceSize - TagSize;
        var key = new byte[length];
        using var aes = new AesGcm(_kek, TagSize);
        aes.Decrypt(wrappedKey.AsSpan(0, NonceSize), wrappedKey.AsSpan(NonceSize, length), wrappedKey.AsSpan(NonceSize + length), key, Aad);
        return Task.FromResult(key);
    }
}
