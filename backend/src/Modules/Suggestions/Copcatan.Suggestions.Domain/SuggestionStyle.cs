namespace Copcatan.Suggestions.Domain;

/// <summary>
/// Cevap tonları. İlk analiz her tondan bir öneri döner (Mesafeli, Cüretkar, Flörtöz);
/// Arkadaşça yalnızca ton düzeltmeyle üretilir (§4.2, §14). Sıra DB'de metin olarak saklanır, değiştirme.
/// </summary>
public enum SuggestionStyle
{
    Distant,
    Bold,
    Flirty,
    Friendly,
}
