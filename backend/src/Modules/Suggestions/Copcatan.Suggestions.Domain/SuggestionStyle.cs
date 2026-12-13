namespace Copcatan.Suggestions.Domain;

/// <summary>
/// Cevap tonları. İlk analiz her tondan bir öneri döner: Arkadaşça, Flörtöz, Cüretkar (ADR-061). Mesafeli yalnızca karşı taraf
/// rahatsızken toparlama önerisidir (§4.8). Sıra DB'de metin olarak saklanır, değiştirme.
/// </summary>
public enum SuggestionStyle
{
    Distant,
    Bold,
    Flirty,
    Friendly,
}
