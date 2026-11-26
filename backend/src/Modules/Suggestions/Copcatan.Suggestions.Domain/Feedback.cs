namespace Copcatan.Suggestions.Domain;

/// <summary>
/// Öneriye verilen beğeni/beğenmeme. Öneri metni, ekran görüntüsü ve karşı tarafın mesajı
/// hiçbir zaman saklanmaz (§8); yalnızca ton ve oy tutulur.
/// </summary>
public sealed class Feedback
{
    private Feedback()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public SuggestionStyle Style { get; private set; }

    public bool IsHelpful { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Feedback Submit(Guid userId, SuggestionStyle style, bool isHelpful, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style));
        }

        return new Feedback { UserId = userId, Style = style, IsHelpful = isHelpful, CreatedAt = now };
    }
}
