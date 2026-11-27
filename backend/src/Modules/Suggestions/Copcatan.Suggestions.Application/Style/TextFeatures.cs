using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Copcatan.Suggestions.Application.Style;

/// <summary>Öneri metnindeki gülme, emoji ve kısaltma/argo sayımı (stil bütçesi ve linter, §4.4, §4.7).</summary>
public static partial class TextFeatures
{
    private static readonly HashSet<string> Slang = new(StringComparer.Ordinal)
    {
        // TR
        "bi", "bişey", "bişi", "tmm", "slm", "nbr", "knk", "kanka", "cnm", "mrb", "kib", "nası", "napıyon", "naptın", "bnce", "sch",
        // EN
        "ngl", "tbh", "lowkey", "highkey", "fr", "imo", "idk", "rn", "btw", "omg", "af", "ur", "pls", "plz", "thx", "tho", "smth",
    };

    private static readonly HashSet<int> LaughEmoji = [0x1F602, 0x1F923, 0x1F606, 0x1F605, 0x1F639];

    public static int CountLaughs(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var count = LaughPattern().Count(text);
        foreach (var rune in text.EnumerateRunes())
        {
            if (LaughEmoji.Contains(rune.Value))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Emoji sayısı; ZWJ dizileri ve ten rengi tek emoji sayılır (grafem kümesi).</summary>
    public static int CountEmoji(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var count = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            foreach (var rune in elements.GetTextElement().EnumerateRunes())
            {
                if (IsPictographic(rune.Value))
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    public static int CountSlang(string text) => Words(text).Count(Slang.Contains);

    public static bool HasLaughOrEmoji(string text) => CountLaughs(text) > 0 || CountEmoji(text) > 0;

    /// <summary>Küçük harfli kelimeler (harf/rakam dizileri, kesme işaretinde bölünür: "instagram'da" → instagram, da).</summary>
    public static IEnumerable<string> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Match m in WordPattern().Matches(text))
        {
            yield return m.Value.ToLower(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>İlk iki kelime; art arda üretimlerde aynı açılışı engellemek için.</summary>
    public static string Opener(string text) => string.Join(' ', Words(text).Take(2));

    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Normalize(NormalizationForm.FormC).Trim();
    }

    private static bool IsPictographic(int cp) =>
        cp is (>= 0x1F000 and <= 0x1FAFF) or (>= 0x2600 and <= 0x27BF) or (>= 0x2B00 and <= 0x2BFF) or 0x2764 or 0x203C or 0x2049 or 0x00A9 or 0x00AE;

    [GeneratedRegex(@"(?<![\p{L}])(?:a?(?:ha){2,}h?|(?:he){2,}h?|(?:hı){2,}|lo+l|lmf?ao+|rofl|xd+|(?:sj){2,}s?|(?:js){2,}j?|(?:kd){2,}k?|asd+f\p{L}*)(?![\p{L}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex LaughPattern();

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex WordPattern();
}
