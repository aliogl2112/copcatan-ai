using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Style;

public enum LengthHint
{
    Brief,
    Moderate,
    Extended,
}

public enum StructureHint
{
    PlayfulQuestion,
    BoldClaim,
    ObservationWithHook,
    CallbackTease,
}

/// <summary>
/// Sunucunun öneri başına seçtiği stil kartı (§4.7: karar LLM'e bırakılmaz). Gülme/emoji/kısaltma açıkça
/// "kullan" veya "kullanma" olarak prompta yazılır; linter uyumu denetler.
/// </summary>
public sealed record StyleCard(SuggestionStyle Tone, bool Laugh, bool Emoji, bool Slang, LengthHint Length, StructureHint Structure)
{
    public int MaxLength => Length switch
    {
        // Gerçek mesajlar kısa (cihaz geri bildirimi 2026-12-15): uzun ve ayrıntılı öneri robot gibi duruyor.
        LengthHint.Brief => 40,
        LengthHint.Moderate => 65,
        _ => 90,
    };
}

/// <summary>Önceki üretimlerden stil izi; istemci yalnızca bellekte, context token içinde şifreli taşır.</summary>
public sealed record StyleTrace(SuggestionStyle Tone, bool Laugh, bool Emoji, bool Slang, string Opener)
{
    public static StyleTrace Of(SuggestionStyle tone, string text) => new(
        tone, TextFeatures.CountLaughs(text) > 0, TextFeatures.CountEmoji(text) > 0, TextFeatures.CountSlang(text) > 0, TextFeatures.Opener(text));
}
