// Stil kartı seçimi güvenlik amaçlı değildir; testte tohumlanabilir olmalıdır (CA5394 bilinçli).
#pragma warning disable CA5394
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Style;

/// <summary>
/// Stil bütçesi (§4.7, §13): bir istekte gülme en fazla bir öneride (≈ %17), emoji en fazla bir öneride (≈ %25),
/// ikisi asla aynı öneride değil, böylece üç önerinin hepsinde gülme/emoji olamaz. Kısaltma en fazla bir kartta.
/// Bir önceki üretimde gülme varsa bu turda gülme olasılığı yarıya iner; aynı ton aynı süsü art arda almaz.
/// </summary>
public sealed class StyleBudget(StyleBudgetOptions options)
{
    public const int HistoryLimit = 6;

    private static readonly SuggestionStyle[] AnalysisTones = [SuggestionStyle.Friendly, SuggestionStyle.Flirty, SuggestionStyle.Bold];

    public StyleBudgetOptions Options { get; } = options;

    public IReadOnlyList<StyleCard> SelectForAnalysis(Random random, IReadOnlyList<StyleTrace> history)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(history);
        var lastLaughTone = history.LastOrDefault(h => h.Laugh)?.Tone;
        var lastEmojiTone = history.LastOrDefault(h => h.Emoji)?.Tone;

        var laughP = lastLaughTone is null ? Options.LaughRequestProbability : Options.LaughRequestProbability / 2;
        var laughIndex = random.NextDouble() < laughP ? PickIndex(random, lastLaughTone, exclude: -1) : -1;
        var emojiIndex = random.NextDouble() < Options.EmojiRequestProbability ? PickIndex(random, lastEmojiTone, exclude: laughIndex) : -1;
        var slangIndex = random.NextDouble() < Options.SlangRequestProbability ? random.Next(AnalysisTones.Length) : -1;

        var lengths = Shuffle(random, [LengthHint.Brief, LengthHint.Moderate, LengthHint.Extended]);
        var structures = Shuffle(random, Enum.GetValues<StructureHint>());
        return [.. AnalysisTones.Select((tone, i) => new StyleCard(tone, i == laughIndex, i == emojiIndex, i == slangIndex, lengths[i], structures[i]))];
    }

    /// <summary>Ton düzeltme: tek öneri; gülme/emoji olasılığı analizdekinin öneri başı oranıyla aynı.</summary>
    public StyleCard SelectForRefine(Random random, SuggestionStyle tone, IReadOnlyList<StyleTrace> history)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(history);
        var recentLaugh = history.TakeLast(3).Any(h => h.Laugh);
        var laugh = !recentLaugh && random.NextDouble() < Options.LaughRequestProbability / 3;
        var emoji = !laugh && random.NextDouble() < Options.EmojiRequestProbability / 3;
        var slang = random.NextDouble() < Options.SlangRequestProbability / 3;
        var length = (LengthHint)random.Next(3);
        var structure = (StructureHint)random.Next(Enum.GetValues<StructureHint>().Length);
        return new StyleCard(tone, laugh, emoji, slang, length, structure);
    }

    public static IReadOnlyList<StyleTrace> Append(IReadOnlyList<StyleTrace> history, IEnumerable<StyleTrace> traces)
    {
        ArgumentNullException.ThrowIfNull(history);
        return [.. history.Concat(traces).TakeLast(HistoryLimit)];
    }

    private static int PickIndex(Random random, SuggestionStyle? avoidTone, int exclude)
    {
        var candidates = Enumerable.Range(0, AnalysisTones.Length)
            .Where(i => i != exclude && AnalysisTones[i] != avoidTone)
            .ToArray();
        return candidates.Length == 0 ? -1 : candidates[random.Next(candidates.Length)];
    }

    private static T[] Shuffle<T>(Random random, T[] items)
    {
        var copy = items.ToArray();
        random.Shuffle(copy);
        return copy;
    }
}

public sealed class StyleBudgetOptions
{
    /// <summary>İstekte bir öneriye gülme kartı verilme olasılığı; öneri başına ≈ p/3.</summary>
    public double LaughRequestProbability { get; set; } = 0.25;

    /// <summary>İstekte bir öneriye emoji kartı verilme olasılığı; öneri başına ≈ p/3.</summary>
    public double EmojiRequestProbability { get; set; } = 0.25;

    public double SlangRequestProbability { get; set; } = 0.35;
}
