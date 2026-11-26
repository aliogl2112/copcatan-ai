namespace Copcatan.Identity.Domain;

/// <summary>Google hesabıyla eşlenen kullanıcı. E-posta yalnızca şifreli + blind index olarak tutulur.</summary>
public sealed class User
{
    public const int GoogleSubjectMaxLength = 255;

    private User()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Google ID token <c>sub</c> değeri.</summary>
    public string GoogleSubject { get; private set; } = string.Empty;

    public byte[]? EmailCiphertext { get; private set; }

    public byte[]? EmailBlindIndex { get; private set; }

    public int? EmailKeyVersion { get; private set; }

    /// <summary>18+ onayının zamanı (yaş kapısı, §4.6).</summary>
    public DateTimeOffset? AdultConfirmedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Hesap silme talebi; 30 gün içinde kalıcı silme işi çalışır (§8).</summary>
    public DateTimeOffset? DeletionRequestedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static User Register(string googleSubject, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(googleSubject);
        if (googleSubject.Length > GoogleSubjectMaxLength)
        {
            throw new ArgumentException($"Google sub en fazla {GoogleSubjectMaxLength} karakter olabilir.", nameof(googleSubject));
        }

        return new User { GoogleSubject = googleSubject, CreatedAt = now };
    }

    public void SetEncryptedEmail(byte[] ciphertext, byte[] blindIndex, int keyVersion)
    {
        EncryptedField.Validate(ciphertext, blindIndex, keyVersion);
        EmailCiphertext = ciphertext;
        EmailBlindIndex = blindIndex;
        EmailKeyVersion = keyVersion;
    }

    /// <summary>İlk onay zamanı korunur; tekrar çağrı değiştirmez.</summary>
    public void ConfirmAdult(DateTimeOffset now) => AdultConfirmedAt ??= now;

    public void RequestDeletion(DateTimeOffset now) => DeletionRequestedAt ??= now;
}
