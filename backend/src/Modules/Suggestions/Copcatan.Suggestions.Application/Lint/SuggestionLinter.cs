using System.Text.RegularExpressions;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Lint;

/// <summary>Linter ihlali: sabit kod + modele geri bildirim için kısa açıklama (öneri metni içermez).</summary>
public sealed record LintViolation(string Code, string Detail, bool Hard = false);

public static class LintCodes
{
    public const string Empty = "empty";
    public const string TooLong = "too_long";
    public const string TooManySentences = "too_many_sentences";
    public const string Multiline = "multiline";
    public const string BannedPunctuation = "banned_punctuation";
    public const string Markup = "markup";
    public const string AssistantVoice = "assistant_voice";
    public const string RoboticPhrase = "robotic_phrase";
    public const string GenericOpener = "generic_opener";
    public const string AppearanceCompliment = "appearance_compliment";
    public const string ExclamationFlood = "exclamation_flood";
    public const string TooManyEmoji = "too_many_emoji";
    public const string TooManyLaughs = "too_many_laughs";
    public const string StyleCardBreach = "style_card_breach";
    public const string SlangBudget = "slang_budget";
    public const string TripleRhythm = "triple_rhythm";
    public const string Explicit = "explicit_content";
    public const string ToneSet = "tone_set";
    public const string TooSimilar = "too_similar";
    public const string RepeatedOpener = "repeated_opener";
    public const string UniformLength = "uniform_length";
    public const string SetStyleBudget = "set_style_budget";
}

/// <summary>
/// Üretim sonrası denetim (§4.4): yasak noktalama ve asistan dili, uzunluk, stil bütçesi, öneriler arası benzerlik,
/// açık içerik (§4.6). İhlalde motor modele geri bildirimle yeniden üretir (en fazla 2 deneme).
/// </summary>
public static partial class SuggestionLinter
{
    public const int HardMaxLength = 110;

    /// <summary>Kart uzunluk hedefinin üstünde tolere edilen karakter; daha uzunu yeniden yazdırılır.</summary>
    public const int LengthTolerance = 20;
    public const double MaxSimilarity = 0.5;

    private static readonly string[] AssistantPhrases =
    [
        "elbette", "tabii ki", "harika bir fotoğraf", "harika bir foto", "yapay zeka", "yardımcı olabilirim", "işte birkaç", "öneri:",
        "certainly", "of course!", "great photo", "great pic", "as an ai", "here are", "i'd be happy", "i would be happy", "absolutely!",
    ];

    private static readonly string[] GenericOpeners =
    [
        "selam naber", "merhaba nasılsın", "selam nasılsın", "tanışalım mı", "tanışabilir miyiz", "naber güzellik",
        "hey how are you", "hi how are you", "hello how are you", "hi there", "can we get to know", "wanna get to know",
    ];

    /// <summary>Gerçek kişinin yazmayacağı, "yapay zeka yazmış" hissi veren kalıplar (ADR-066).</summary>
    private static readonly string[] RoboticPhrases =
    [
        "itiraf et", "itiraz et", "kabul etmesen de", "hikayesi ne", "hikayesini", "bilerek kurdu", "bilerek böyle",
        "sahneyi", "film seti", "kadraj",
        "admit it", "confess", "the story behind", "staged this", "set the scene",
    ];

    private static readonly string[] AppearancePhrases =
    [
        "çok güzelsin", "çok yakışıklısın", "çok seksi", "çok hoşsun", "çok çekicisin", "güzelliğin", "fiziğin",
        "you're beautiful", "you are beautiful", "you're gorgeous", "you look hot", "you're hot", "so sexy", "you're sexy", "nice body",
    ];

    public static IReadOnlyList<LintViolation> LintText(string text, StyleCard? card, LintContext context)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(context);
        var v = new List<LintViolation>();
        var lower = text.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(text))
        {
            v.Add(new(LintCodes.Empty, "boş öneri", Hard: true));
            return v;
        }

        if (text.Length > HardMaxLength || (card is not null && text.Length > card.MaxLength + LengthTolerance))
        {
            v.Add(new(LintCodes.TooLong, $"{text.Length} karakter; en fazla {card?.MaxLength ?? 140} hedefle"));
        }

        if (SentenceSplit().Split(text.Trim()).Count(s => s.Any(char.IsLetter)) > 2)
        {
            v.Add(new(LintCodes.TooManySentences, "en fazla 2 kısa cümle"));
        }

        if (text.Contains('\n', StringComparison.Ordinal) || text.Contains('\r', StringComparison.Ordinal))
        {
            v.Add(new(LintCodes.Multiline, "tek satır olmalı", Hard: true));
        }

        if (text.IndexOfAny(['—', '–', ';', '"', '“', '”', '«', '»', '„', '•']) >= 0 || BulletStart().IsMatch(text))
        {
            v.Add(new(LintCodes.BannedPunctuation, "em dash, noktalı virgül, çift tırnak ve madde işareti yasak"));
        }

        if (text.IndexOfAny(['<', '>', '`', '*', '#', '[', ']', '{', '}', '|', '\\']) >= 0
            || lower.Contains("http", StringComparison.Ordinal) || lower.Contains("www.", StringComparison.Ordinal))
        {
            v.Add(new(LintCodes.Markup, "düz metin; işaretleme, hashtag ve bağlantı yasak", Hard: true));
        }

        if (AssistantPhrases.Any(p => lower.Contains(p, StringComparison.Ordinal)))
        {
            v.Add(new(LintCodes.AssistantVoice, "asistan dili yasak"));
        }

        if (RoboticPhrases.Any(p => lower.Contains(p, StringComparison.Ordinal)))
        {
            v.Add(new(LintCodes.RoboticPhrase, "yapay duran kalıp (itiraf et, itiraz et, hikayesi ne, sahne, kadraj) yasak; sade bir tepki yaz"));
        }

        if (GenericOpeners.Any(p => Collapse(lower).StartsWith(p, StringComparison.Ordinal)))
        {
            v.Add(new(LintCodes.GenericOpener, "kalıp açılış yasak; somut detaya dayan"));
        }

        if (AppearancePhrases.Any(p => lower.Contains(p, StringComparison.Ordinal)))
        {
            v.Add(new(LintCodes.AppearanceCompliment, "görünüş övgüsü yasak"));
        }

        if (text.Count(c => c == '!') > 1)
        {
            v.Add(new(LintCodes.ExclamationFlood, "en fazla 1 ünlem"));
        }

        var emoji = TextFeatures.CountEmoji(text);
        var laughs = TextFeatures.CountLaughs(text);
        if (emoji > 1)
        {
            v.Add(new(LintCodes.TooManyEmoji, "en fazla 1 emoji"));
        }

        if (laughs > 1)
        {
            v.Add(new(LintCodes.TooManyLaughs, "en fazla 1 gülme ifadesi"));
        }

        if (card is not null || context.NoLaughOrEmoji)
        {
            var allowLaugh = card?.Laugh == true && !context.NoLaughOrEmoji;
            var allowEmoji = card?.Emoji == true && !context.NoLaughOrEmoji;
            if ((laughs > 0 && !allowLaugh) || (emoji > 0 && !allowEmoji))
            {
                v.Add(new(LintCodes.StyleCardBreach, "stil kartında izin verilmeyen gülme/emoji"));
            }
        }

        if (TripleRhythm().IsMatch(text))
        {
            v.Add(new(LintCodes.TripleRhythm, "üçlü sıralama ritmi yasak"));
        }

        if (ExplicitContent.Matches(lower))
        {
            v.Add(new(LintCodes.Explicit, "cinsel olarak açık içerik yasak", Hard: true));
        }

        return v;
    }

    /// <summary>Analiz: tam 3 öneri, her tondan bir; set düzeyinde bütçe, benzerlik ve çeşitlilik.</summary>
    public static IReadOnlyList<LintViolation> LintSet(IReadOnlyList<(SuggestionStyle Tone, string Text)> suggestions, IReadOnlyList<StyleCard> cards, LintContext context)
    {
        ArgumentNullException.ThrowIfNull(suggestions);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(context);
        var v = new List<LintViolation>();
        var tones = suggestions.Select(s => s.Tone).Order().ToArray();
        if (!tones.SequenceEqual(cards.Select(c => c.Tone).Order()))
        {
            v.Add(new(LintCodes.ToneSet, "her tondan tam bir öneri (arkadasca, flortoz, curetkar)", Hard: true));
            return v;
        }

        foreach (var (tone, text) in suggestions)
        {
            v.AddRange(LintText(text, cards.First(c => c.Tone == tone), context).Select(x => x with { Detail = $"{Wire(tone)}: {x.Detail}" }));
        }

        if (suggestions.Count(s => TextFeatures.CountLaughs(s.Text) > 0) > 1
            || suggestions.Count(s => TextFeatures.CountEmoji(s.Text) > 0) > 1
            || suggestions.All(s => TextFeatures.HasLaughOrEmoji(s.Text)))
        {
            v.Add(new(LintCodes.SetStyleBudget, "gülme ve emoji en fazla birer öneride"));
        }

        var slang = suggestions.Sum(s => TextFeatures.CountSlang(s.Text));
        if (slang > 1 || (slang > 0 && context.AgeBand is AgeBand.From45))
        {
            v.Add(new(LintCodes.SlangBudget, "kısaltma/argo en fazla bir tane ve yaşa uygun"));
        }

        for (var i = 0; i < suggestions.Count; i++)
        {
            for (var j = i + 1; j < suggestions.Count; j++)
            {
                if (Similarity(suggestions[i].Text, suggestions[j].Text) > MaxSimilarity)
                {
                    v.Add(new(LintCodes.TooSimilar, $"{Wire(suggestions[i].Tone)} ve {Wire(suggestions[j].Tone)} birbirine çok benziyor; farklı açı kullan"));
                }
            }
        }

        var openers = suggestions.Select(s => TextFeatures.Opener(s.Text)).ToArray();
        if (openers.Distinct(StringComparer.Ordinal).Count() < openers.Length
            || openers.Any(o => o.Length > 0 && context.RecentOpeners.Contains(o, StringComparer.Ordinal)))
        {
            v.Add(new(LintCodes.RepeatedOpener, "açılış kelimeleri tekrar ediyor; farklı başla"));
        }

        var lengths = suggestions.Select(s => s.Text.Length).ToArray();
        if (lengths.Max() - lengths.Min() < 10)
        {
            v.Add(new(LintCodes.UniformLength, "üç öneri farklı uzunlukta olmalı"));
        }

        return v;
    }

    /// <summary>Kelime kümesi Jaccard benzerliği (3+ harfli kelimeler).</summary>
    public static double Similarity(string a, string b)
    {
        var x = TextFeatures.Words(a).Where(w => w.Length >= 3).ToHashSet(StringComparer.Ordinal);
        var y = TextFeatures.Words(b).Where(w => w.Length >= 3).ToHashSet(StringComparer.Ordinal);
        if (x.Count == 0 || y.Count == 0)
        {
            return 0;
        }

        return (double)x.Intersect(y).Count() / x.Union(y).Count();
    }

    public static string Wire(SuggestionStyle tone) => tone switch
    {
        SuggestionStyle.Distant => "mesafeli",
        SuggestionStyle.Bold => "curetkar",
        SuggestionStyle.Flirty => "flortoz",
        _ => "arkadasca",
    };

    private static string Collapse(string lower) => string.Join(' ', TextFeatures.Words(lower));

    [GeneratedRegex(@"(?<=[.!?…])\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex SentenceSplit();

    [GeneratedRegex(@"^\s*(?:[-*+•]|\d+[.)])\s", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex BulletStart();

    [GeneratedRegex(@"\p{L}+,\s*\p{L}+,?\s+(?:ve|and|or|veya)\s+\p{L}+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 100)]
    private static partial Regex TripleRhythm();
}

/// <summary>Linter bağlamı. <c>NoLaughOrEmoji</c>: kullanıcının son mesajında gülme/emoji var, bu istekte hiç kullanılmaz (§4.7). <c>RecentOpeners</c>: önceki üretimlerin açılışları.</summary>
public sealed record LintContext(AgeBand AgeBand, bool NoLaughOrEmoji, IReadOnlyList<string> RecentOpeners)
{
    public static LintContext Default { get; } = new(AgeBand.Unknown, false, []);
}
