namespace Copcatan.Platform.Domain;

/// <summary>
/// Uzaktan yapılandırma (§5: kill-switch, model/kota ayarı). Sır tutulmaz; sırlar Key Vault'tadır.
/// </summary>
public sealed class AppConfigEntry
{
    public const int KeyMaxLength = 128;
    public const int ValueMaxLength = 4000;

    private AppConfigEntry()
    {
    }

    public string Key { get; private set; } = string.Empty;

    public string Value { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static AppConfigEntry Create(string key, string value, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > KeyMaxLength || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or ':'))
        {
            throw new ArgumentException($"Anahtar en fazla {KeyMaxLength} karakter ve [A-Za-z0-9._:-] olmalı.", nameof(key));
        }

        var entry = new AppConfigEntry { Key = key };
        entry.Update(value, now);
        return entry;
    }

    public void Update(string value, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > ValueMaxLength)
        {
            throw new ArgumentException($"Değer en fazla {ValueMaxLength} karakter olabilir.", nameof(value));
        }

        Value = value;
        UpdatedAt = now;
    }
}
