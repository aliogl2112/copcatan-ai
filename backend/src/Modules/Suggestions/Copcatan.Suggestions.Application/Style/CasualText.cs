using System.Buffers;
using System.Text;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Style;

/// <summary>
/// Gündelik DM yazımı (ADR-061): öneriler resmî yazışma değildir. Model ne yazarsa yazsın sunucu son biçimi uygular:
/// Türkçede şapkalı harf kullanılmaz (hikâye → hikaye, kâr → kar), mesaj sonundaki tek nokta atılır ve soru işareti
/// çoğu mesajda atılır (gerçek sohbette soruların çoğu işaretsiz yazılır; kullanıcı gözlemi: 10 sorudan en fazla 2).
/// Ünlem ve üç noktaya dokunulmaz.
/// </summary>
public static class CasualText
{
    private static readonly SearchValues<char> Circumflex = SearchValues.Create("âÂîÎûÛ");

    /// <summary>Soru işaretinin korunacağı mesaj oranı; karar mesaj başına rastgele verilir.</summary>
    public const double QuestionMarkKeepRate = 0.2;

    public static string Apply(string text, ReplyLanguage language, bool keepQuestionMark = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = language == ReplyLanguage.Tr ? StripCircumflex(text) : text;
        if (!keepQuestionMark)
        {
            result = DropQuestionMarks(result);
        }

        return DropFinalPeriod(result);
    }

    /// <summary>"mı?" → "mı"; cümle içindeki "? " tek boşluğa iner. Art arda işaretler ("?!") de atılır, ünlem kalır.</summary>
    private static string DropQuestionMarks(string text) =>
        text.Contains('?', StringComparison.Ordinal) ? string.Join(' ', text.Replace("?", " ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries)) : text;

    private static string StripCircumflex(string text)
    {
        if (text.AsSpan().IndexOfAny(Circumflex) < 0)
        {
            return text;
        }

        var b = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            b.Append(c switch
            {
                'â' => 'a',
                'Â' => 'A',
                'î' => 'i',
                'Î' => 'İ',
                'û' => 'u',
                'Û' => 'U',
                _ => c,
            });
        }

        return b.ToString();
    }

    private static string DropFinalPeriod(string text)
    {
        var trimmed = text.TrimEnd();
        return trimmed.Length > 1 && trimmed[^1] == '.' && trimmed[^2] != '.' ? trimmed[..^1].TrimEnd() : trimmed;
    }
}
