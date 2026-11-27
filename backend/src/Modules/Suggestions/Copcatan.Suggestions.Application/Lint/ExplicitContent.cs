using System.Text.RegularExpressions;

namespace Copcatan.Suggestions.Application.Lint;

/// <summary>
/// İkinci savunma hattı (§4.6): açık cinsel ve aşağılayıcı kelimeler (TR/EN). Asıl tavan prompttadır; bu liste
/// modelin kaçırdığını yakalar. Eşleşme küçük harfe çevrilmiş metinde, kelime sınırıyla.
/// </summary>
public static partial class ExplicitContent
{
    public static bool Matches(string lower)
    {
        ArgumentNullException.ThrowIfNull(lower);
        return Pattern().IsMatch(lower);
    }

    [GeneratedRegex(
        @"(?<![\p{L}])(?:seks\p{L}*|sevişe?\p{L}*|sikiş\p{L}*|sik(?:mek|eyim|erim|tir|ik|iş)\p{L}*|yarr?ak\p{L}*|amc[ıi]k\p{L}*|orospu\p{L}*|porno?\p{L}*|çıplak\p{L}*|azgın\p{L}*|oral\b|boşal(?:dım|acağım|mak)\p{L}*|meme(?:ler|lerin|lerini|ni)\b|göğüsler\p{L}*"
        + @"|sex\p{L}*|fuck\p{L}*|dick\p{L}*|cocks?\b|puss(?:y|ies)|cum(?:ming|s)?\b|horny|nudes?\b|naked|blowjob\p{L}*|orgasm\p{L}*|porn\p{L}*|boobs?\b|tits?\b|slut\p{L}*|whore\p{L}*|undress\p{L}*)",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Pattern();
}
