using System.Buffers;
using System.Text;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Style;

/// <summary>
/// Gündelik DM yazımı (ADR-061): öneriler resmî yazışma değildir. Model ne yazarsa yazsın sunucu son biçimi uygular:
/// Türkçede şapkalı harf kullanılmaz (hikâye → hikaye, kâr → kar) ve mesaj sonundaki tek nokta atılır. Soru ve ünlem
/// işaretine, üç noktaya dokunulmaz.
/// </summary>
public static class CasualText
{
    private static readonly SearchValues<char> Circumflex = SearchValues.Create("âÂîÎûÛ");

    public static string Apply(string text, ReplyLanguage language)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = language == ReplyLanguage.Tr ? StripCircumflex(text) : text;
        return DropFinalPeriod(result);
    }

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
