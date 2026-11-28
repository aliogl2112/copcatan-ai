namespace Copcatan.Suggestions.Domain;

/// <summary>Bildirim nedeni (Play AI-generated content politikası, §4.5, §11).</summary>
public enum ReportReason
{
    Sexual,
    Harassment,
    Hate,
    Minor,
    SelfHarm,
    Other,
}

/// <summary>
/// Kullanıcının "Bildir" ile gönderdiği AI önerisi (ADR-049). İnceleme için yalnızca bildirilen öneri metni şifreli
/// (AES-256-GCM, kolon şifreleme) ve kısa süre saklanır; ekran görüntüsü, karşı tarafın mesajı ve bağlam asla alınmaz.
/// </summary>
public sealed class ContentReport
{
    public const int MaxTextLength = 500;

    private ContentReport()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public SuggestionStyle Style { get; private set; }

    public ReportReason Reason { get; private set; }

    public byte[] TextCiphertext { get; private set; } = [];

    public int TextKeyVersion { get; private set; }

    public string PromptVersion { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static ContentReport Create(
        Guid userId, SuggestionStyle style, ReportReason reason, byte[] textCiphertext, int keyVersion, string promptVersion, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        ArgumentNullException.ThrowIfNull(textCiphertext);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);
        if (!Enum.IsDefined(style) || !Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(style));
        }

        return new ContentReport
        {
            UserId = userId, Style = style, Reason = reason, TextCiphertext = textCiphertext, TextKeyVersion = keyVersion,
            PromptVersion = promptVersion, CreatedAt = now,
        };
    }
}
