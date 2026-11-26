namespace Copcatan.BuildingBlocks.Security.Cryptography;

/// <summary>
/// Kolon şifreleme ayarları (ADR-013). Buradaki anahtarlar KEK ile sarılmıştır; tek başına sır değildir,
/// ama yine de repoya yazılmaz. Üretimde KEK Key Vault'tadır (<see cref="KeyVaultKeyId"/>).
/// </summary>
public sealed class FieldEncryptionOptions
{
    public const string SectionName = "FieldEncryption";

    /// <summary>Yeni şifrelemelerde kullanılan DEK sürümü (<c>key_version</c>).</summary>
    public int ActiveKeyVersion { get; set; }

    /// <summary>Sürüm → KEK ile sarılmış DEK (base64). Eski sürümler çözme için kalır (rotasyon).</summary>
    public IList<DataKeyOptions> DataKeys { get; } = [];

    /// <summary>KEK ile sarılmış blind index HMAC kökü (base64). Değişirse aramalar bozulur; yeniden hesaplama gerekir.</summary>
    public string? WrappedBlindIndexKey { get; set; }

    /// <summary>Key Vault anahtar kimliği (https://{vault}.vault.azure.net/keys/{ad}/{sürüm}). Üretimde zorunlu.</summary>
    public Uri? KeyVaultKeyId { get; set; }

    /// <summary>Yalnızca yerel geliştirme: base64 32 bayt KEK (user-secrets). Üretimde yasak.</summary>
    public string? LocalKek { get; set; }
}

public sealed class DataKeyOptions
{
    public int Version { get; set; }

    public string WrappedKey { get; set; } = string.Empty;
}
