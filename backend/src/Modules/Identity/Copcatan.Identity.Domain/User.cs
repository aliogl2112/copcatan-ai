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

    /// <summary>Kabul edilen kullanım koşulları sürümü (§4.6: doğum tarihi değil, yalnızca onay + koşul sürümü saklanır).</summary>
    public string? TermsVersion { get; private set; }

    public DateTimeOffset? TermsAcceptedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public const int TermsVersionMaxLength = 32;

    /// <summary>Koşul sürümü değiştiyse kaydeder. Sürüm yalnızca [A-Za-z0-9._-] karakterleri içerir.</summary>
    public void AcceptTerms(string termsVersion, DateTimeOffset now)
    {
        if (!IsValidTermsVersion(termsVersion))
        {
            throw new ArgumentException("Koşul sürümü geçersiz.", nameof(termsVersion));
        }

        if (!string.Equals(TermsVersion, termsVersion, StringComparison.Ordinal))
        {
            TermsVersion = termsVersion;
            TermsAcceptedAt = now;
        }
    }

    public static bool IsValidTermsVersion(string? value) =>
        value is { Length: > 0 and <= TermsVersionMaxLength }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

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

    public const int PreferenceMaxLength = 8;

    /// <summary>Desteklenen arayüz/mesaj dilleri (§10). Yeni dil yalnızca buraya ve istemci JSON'una eklenir.</summary>
    public static readonly IReadOnlySet<string> SupportedLanguages = new HashSet<string>(StringComparer.Ordinal) { "tr", "en" };

    public static readonly IReadOnlySet<string> SupportedThemes = new HashSet<string>(StringComparer.Ordinal) { "system", "light", "dark" };

    /// <summary>Kullanıcının seçtiği dil (§10: istemci MMKV'de tutar, sunucuya yalnızca tercih olarak yazılır).</summary>
    public string? PreferredLanguage { get; private set; }

    public string? ThemePreference { get; private set; }

    /// <summary>"Mesaj dilini sohbetten algıla" (§10), varsayılan kapalı.</summary>
    public bool DetectMessageLanguage { get; private set; }

    public DateTimeOffset? PreferencesUpdatedAt { get; private set; }

    /// <summary>İlk açılış öğreticisi bitirildi veya atlandı (§9). Tek yönlüdür: yeniden kurulumda/başka cihazda tur tekrar çıkmaz.</summary>
    public DateTimeOffset? TourCompletedAt { get; private set; }

    /// <summary>İlk tamamlanma zamanı korunur; Ayarlar'dan tekrar izlemek sunucu kaydını değiştirmez.</summary>
    public void CompleteTour(DateTimeOffset now) => TourCompletedAt ??= now;

    /// <summary>Yalnızca verilen alanları günceller. Geçersiz değer <see cref="ArgumentException"/> fırlatır, hiçbir alan yazılmaz.</summary>
    public void UpdatePreferences(string? language, string? theme, bool? detectMessageLanguage, DateTimeOffset now)
    {
        if (language is not null && !SupportedLanguages.Contains(language))
        {
            throw new ArgumentException("Dil desteklenmiyor.", nameof(language));
        }

        if (theme is not null && !SupportedThemes.Contains(theme))
        {
            throw new ArgumentException("Tema geçersiz.", nameof(theme));
        }

        var changed = false;
        if (language is not null && !string.Equals(PreferredLanguage, language, StringComparison.Ordinal))
        {
            PreferredLanguage = language;
            changed = true;
        }

        if (theme is not null && !string.Equals(ThemePreference, theme, StringComparison.Ordinal))
        {
            ThemePreference = theme;
            changed = true;
        }

        if (detectMessageLanguage is { } detect && detect != DetectMessageLanguage)
        {
            DetectMessageLanguage = detect;
            changed = true;
        }

        if (changed)
        {
            PreferencesUpdatedAt = now;
        }
    }

    /// <summary>İlk onay zamanı korunur; tekrar çağrı değiştirmez.</summary>
    public void ConfirmAdult(DateTimeOffset now) => AdultConfirmedAt ??= now;

    public void RequestDeletion(DateTimeOffset now) => DeletionRequestedAt ??= now;
}
