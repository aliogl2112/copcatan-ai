namespace Copcatan.Suggestions.Domain;

/// <summary>
/// Ton düzeltme merdiveni (§4.7): her "daha X" bir kademe kaydırır. Sıcaklık 0 (mesafeli) → 3 (tavan: imalı, olgun
/// flört; açık cinsellik asla, §4.6). Cüretkârlık 0 → 2. Kaç kez uygulanırsa uygulansın tavan aşılmaz.
/// </summary>
public readonly record struct ToneLevel
{
    public const int MaxWarmth = 3;
    public const int MaxBoldness = 2;

    public ToneLevel(int warmth, int boldness)
    {
        Warmth = Math.Clamp(warmth, 0, MaxWarmth);
        Boldness = Math.Clamp(boldness, 0, MaxBoldness);
    }

    public int Warmth { get; }

    public int Boldness { get; }

    public bool AtFlirtCeiling => Warmth == MaxWarmth;

    /// <summary>Kademeden türeyen ton etiketi.</summary>
    public SuggestionStyle Style => this switch
    {
        { Warmth: >= 2 } => SuggestionStyle.Flirty,
        { Boldness: >= 1 } => SuggestionStyle.Bold,
        { Warmth: 1 } => SuggestionStyle.Friendly,
        _ => SuggestionStyle.Distant,
    };

    public static ToneLevel For(SuggestionStyle style) => style switch
    {
        SuggestionStyle.Distant => new(0, 0),
        SuggestionStyle.Friendly => new(1, 0),
        SuggestionStyle.Bold => new(1, 2),
        SuggestionStyle.Flirty => new(2, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(style)),
    };

    public ToneLevel Apply(RefineAction action) => action switch
    {
        RefineAction.Regenerate => this,
        RefineAction.MoreFlirty => new(Warmth + 1, Boldness),
        RefineAction.MoreDistant => new(Warmth - 1, Boldness - 1),
        RefineAction.MoreFriendly => new(1, 0),
        RefineAction.MoreBold => new(Math.Min(Warmth, 1), Boldness + 1),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}
