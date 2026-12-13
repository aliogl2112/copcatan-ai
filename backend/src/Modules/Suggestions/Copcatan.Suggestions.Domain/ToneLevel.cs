namespace Copcatan.Suggestions.Domain;

/// <summary>
/// Ton düzeltme (§4.7, ADR-061): kartın tonu sabittir, düğmeler yalnızca o tonun yoğunluğunu değiştirir. "Daha flörtöz"
/// flörtöz kartı bir kademe güçlendirir; "Daha mesafeli" flörtöz kartı flörtöz bırakıp yumuşatır, düz mesafeli bir mesaja
/// çevirmez. Yoğunluk 0 (tonun en yumuşak hâli) → 3 (tavan; flörtte imalı ve olgun, açık cinsellik asla, §4.6).
/// </summary>
public readonly record struct ToneLevel
{
    public const int MinIntensity = 0;
    public const int MaxIntensity = 3;

    /// <summary>İlk üretimde her kartın yoğunluğu: iki yönde de yer kalır.</summary>
    public const int InitialIntensity = 1;

    public ToneLevel(SuggestionStyle style, int intensity)
    {
        Style = style;
        Intensity = Math.Clamp(intensity, MinIntensity, MaxIntensity);
    }

    public SuggestionStyle Style { get; }

    public int Intensity { get; }

    public bool AtCeiling => Intensity == MaxIntensity;

    public bool AtFloor => Intensity == MinIntensity;

    public static ToneLevel For(SuggestionStyle style) => new(style, InitialIntensity);

    /// <summary>Kartta gösterilen düğmeler (§2.4): her kartta yalnızca kendi tonunu güçlendiren düğme ve "Daha mesafeli".</summary>
    public static IReadOnlyList<RefineAction> ActionsFor(SuggestionStyle style) => style switch
    {
        SuggestionStyle.Friendly => [RefineAction.Regenerate, RefineAction.MoreFriendly, RefineAction.MoreDistant],
        SuggestionStyle.Flirty => [RefineAction.Regenerate, RefineAction.MoreDistant, RefineAction.MoreFlirty],
        SuggestionStyle.Bold => [RefineAction.Regenerate, RefineAction.MoreDistant, RefineAction.MoreBold],

        // Yalnızca toparlama (§4.8) kartı: "Daha mesafeli" daha ölçülü ve saygılı yapar.
        _ => [RefineAction.Regenerate, RefineAction.MoreDistant],
    };

    public bool Allows(RefineAction action) => ActionsFor(Style).Contains(action);

    /// <summary>Düğme sınırda mı (tavan veya taban): metin aynı kademede, yeni bir açıyla yazılır.</summary>
    public bool AtLimitFor(RefineAction action) => Direction(action) switch
    {
        > 0 => AtCeiling,
        < 0 => AtFloor,
        _ => false,
    };

    /// <summary>Ton asla değişmez; yalnızca yoğunluk kayar. İzin verilmeyen düğme <see cref="ArgumentException"/>.</summary>
    public ToneLevel Apply(RefineAction action) => Allows(action)
        ? new(Style, Intensity + Direction(action))
        : throw new ArgumentException($"{action} bu kartta yok.", nameof(action));

    /// <summary>+1 tonu güçlendirir, -1 yumuşatır. Mesafeli (toparlama) kartında "Daha mesafeli" o tonu güçlendirir.</summary>
    private int Direction(RefineAction action) => action switch
    {
        RefineAction.Regenerate => 0,
        RefineAction.MoreDistant => Style == SuggestionStyle.Distant ? 1 : -1,
        _ => 1,
    };
}
