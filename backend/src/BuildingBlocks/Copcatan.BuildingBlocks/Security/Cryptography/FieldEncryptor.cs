using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;

namespace Copcatan.BuildingBlocks.Security.Cryptography;

/// <summary>Şifrelenmiş kolon değeri: domain'deki <c>EncryptedField</c> sözleşmesiyle aynı biçim.</summary>
public sealed record EncryptedValue(byte[] Ciphertext, byte[] BlindIndex, int KeyVersion);

/// <summary>
/// Kolon seviyesinde uygulama şifrelemesi (§8, ADR-013): AES-256-GCM, DEK sürümlü (zarf şifreleme),
/// aranacak alanlar için HMAC-SHA256 blind index. <c>purpose</c> (ör. "identity.users.email") AAD'ye ve
/// blind index anahtarına girer; bir kolonun şifreli değeri başka kolona taşınırsa çözülmez.
/// </summary>
public interface IFieldEncryptor
{
    /// <summary>Şifreli metin + blind index + aktif anahtar sürümü.</summary>
    EncryptedValue Protect(string plaintext, string purpose);

    string Decrypt(byte[] ciphertext, int keyVersion, string purpose);

    /// <summary>Normalize edilmiş değerin 32 baytlık deterministik özeti (arama için).</summary>
    byte[] BlindIndex(string normalizedValue, string purpose);
}

/// <summary>Açılmış anahtarlar (yalnızca bellekte). Açılışta <see cref="FieldEncryptionKeyRingInitializer"/> doldurur.</summary>
public sealed class FieldEncryptionKeyRing
{
    private FrozenDictionary<int, byte[]>? _dataKeys;
    private byte[]? _blindIndexRoot;

    public int ActiveVersion { get; private set; }

    public bool IsLoaded => _dataKeys is not null;

    internal void Load(IReadOnlyDictionary<int, byte[]> dataKeys, int activeVersion, byte[] blindIndexRoot)
    {
        if (!dataKeys.ContainsKey(activeVersion))
        {
            throw new InvalidOperationException($"Aktif anahtar sürümü {activeVersion} tanımlı değil.");
        }

        if (dataKeys.Values.Any(k => k.Length != 32) || blindIndexRoot.Length != 32)
        {
            throw new InvalidOperationException("DEK ve blind index anahtarı 32 bayt olmalı.");
        }

        _dataKeys = dataKeys.ToFrozenDictionary();
        _blindIndexRoot = blindIndexRoot;
        ActiveVersion = activeVersion;
    }

    internal byte[] DataKey(int version) =>
        (_dataKeys ?? throw new InvalidOperationException("Anahtar halkası yüklenmedi.")).TryGetValue(version, out var key)
            ? key
            : throw new CryptographicException($"Anahtar sürümü {version} bilinmiyor.");

    internal byte[] BlindIndexRoot => _blindIndexRoot ?? throw new InvalidOperationException("Anahtar halkası yüklenmedi.");
}

internal sealed class FieldEncryptor(FieldEncryptionKeyRing keyRing) : IFieldEncryptor
{
    /// <summary>Biçim baytı + nonce + etiket: 1 + 12 + 16.</summary>
    public const int Overhead = 1 + NonceSize + TagSize;

    /// <summary><c>EncryptedField.MaxCiphertextLength</c> (512) ile uyumlu en büyük açık metin.</summary>
    public const int MaxPlaintextBytes = 512 - Overhead;

    private const byte FormatV1 = 1;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly ConcurrentDictionary<string, byte[]> _blindKeys = new(StringComparer.Ordinal);

    public EncryptedValue Protect(string plaintext, string purpose)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var version = keyRing.ActiveVersion;
        return new EncryptedValue(Encrypt(plaintext, version, purpose), BlindIndex(plaintext, purpose), version);
    }

    public string Decrypt(byte[] ciphertext, int keyVersion, string purpose)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (ciphertext.Length < Overhead || ciphertext[0] != FormatV1)
        {
            throw new CryptographicException("Şifreli metin biçimi geçersiz.");
        }

        var length = ciphertext.Length - Overhead;
        var plaintext = new byte[length];
        using var aes = new AesGcm(keyRing.DataKey(keyVersion), TagSize);
        aes.Decrypt(
            ciphertext.AsSpan(1, NonceSize),
            ciphertext.AsSpan(1 + NonceSize, length),
            ciphertext.AsSpan(1 + NonceSize + length, TagSize),
            plaintext,
            Aad(purpose, keyVersion));
        return Encoding.UTF8.GetString(plaintext);
    }

    public byte[] BlindIndex(string normalizedValue, string purpose)
    {
        ArgumentNullException.ThrowIfNull(normalizedValue);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var key = _blindKeys.GetOrAdd(purpose, static (p, root) =>
            HKDF.DeriveKey(HashAlgorithmName.SHA256, root, 32, salt: [], info: Encoding.UTF8.GetBytes("blind-index:" + p)),
            keyRing.BlindIndexRoot);
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(normalizedValue));
    }

    private byte[] Encrypt(string plaintext, int version, string purpose)
    {
        var data = Encoding.UTF8.GetBytes(plaintext);
        if (data.Length > MaxPlaintextBytes)
        {
            throw new ArgumentException($"Açık metin en fazla {MaxPlaintextBytes} bayt olabilir.", nameof(plaintext));
        }

        var output = new byte[Overhead + data.Length];
        output[0] = FormatV1;
        var nonce = output.AsSpan(1, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(keyRing.DataKey(version), TagSize);
        aes.Encrypt(nonce, data, output.AsSpan(1 + NonceSize, data.Length), output.AsSpan(1 + NonceSize + data.Length, TagSize), Aad(purpose, version));
        return output;
    }

    private static byte[] Aad(string purpose, int version) =>
        Encoding.UTF8.GetBytes($"copcatan.field.v1|{purpose}|{version.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
}
