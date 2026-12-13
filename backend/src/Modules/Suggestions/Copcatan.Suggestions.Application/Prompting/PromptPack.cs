using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Prompting;

/// <summary>Sürümlü prompt paketi (<c>/prompts</c>, §4.4). Açılışta bir kez yüklenir ve doğrulanır.</summary>
/// <remarks><c>ProfileNotes</c>: ekran başına not çıkarımı; <c>Profile</c>: notlardan ilk DM üretiminin ek kuralları (§4.10).</remarks>
public sealed record PromptPack(
    string Version, string System, string Refine, IReadOnlyDictionary<ReplyLanguage, LanguagePack> Languages, string ProfileNotes = "", string Profile = "");

/// <summary>Dil paketi: yerel stil paketi (<c>prompts/{dil}/style.md</c>) ve örnekler.</summary>
public sealed record LanguagePack(ReplyLanguage Language, string Style, IReadOnlyList<FewShotExample> Examples);

/// <summary>Bir örnek: ekran bağlamı (görselin veya sohbetin metin tarifi) ve her tondan bir öneri.</summary>
public sealed record FewShotExample(string Id, DetectedMode Mode, string AgeBand, string Stage, string Context, string Friendly, string Flirty, string Bold)
{
    public IReadOnlyList<(SuggestionStyle Tone, string Text)> Suggestions =>
        [(SuggestionStyle.Friendly, Friendly), (SuggestionStyle.Flirty, Flirty), (SuggestionStyle.Bold, Bold)];
}

public interface IPromptLibrary
{
    PromptPack Current { get; }
}

public static class PromptRules
{
    public const int MinExamplesPerLanguage = 30;
}
