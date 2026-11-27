using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Engine;

/// <summary>Sözleşmedeki (§4.2) sabit değer adları; model çıktısı ve API yanıtı aynı adları kullanır.</summary>
public static class Wire
{
    public static string Tone(SuggestionStyle tone) => tone switch
    {
        SuggestionStyle.Distant => "mesafeli",
        SuggestionStyle.Bold => "curetkar",
        SuggestionStyle.Flirty => "flortoz",
        SuggestionStyle.Friendly => "arkadasca",
        _ => throw new ArgumentOutOfRangeException(nameof(tone)),
    };

    public static SuggestionStyle? ParseTone(string? value) => value switch
    {
        "mesafeli" => SuggestionStyle.Distant,
        "curetkar" => SuggestionStyle.Bold,
        "flortoz" => SuggestionStyle.Flirty,
        "arkadasca" => SuggestionStyle.Friendly,
        _ => null,
    };

    public static string Mode(DetectedMode mode) => mode switch
    {
        DetectedMode.Image => "image",
        DetectedMode.Chat => "chat",
        _ => "unsupported",
    };

    public static DetectedMode? ParseMode(string? value) => value switch
    {
        "image" => DetectedMode.Image,
        "chat" => DetectedMode.Chat,
        "unsupported" => DetectedMode.Unsupported,
        _ => null,
    };

    public static string Language(ReplyLanguage language) => language == ReplyLanguage.Tr ? "tr" : "en";

    public static ReplyLanguage? ParseLanguage(string? value) => value switch
    {
        "tr" => ReplyLanguage.Tr,
        "en" => ReplyLanguage.En,
        _ => null,
    };

    public static string Age(AgeBand band) => band switch
    {
        AgeBand.From18To24 => "18-24",
        AgeBand.From25To34 => "25-34",
        AgeBand.From35To44 => "35-44",
        AgeBand.From45 => "45+",
        AgeBand.MinorSuspected => "minor_suspected",
        _ => "unknown",
    };

    public static AgeBand? ParseAge(string? value) => value switch
    {
        "18-24" => AgeBand.From18To24,
        "25-34" => AgeBand.From25To34,
        "35-44" => AgeBand.From35To44,
        "45+" => AgeBand.From45,
        "minor_suspected" => AgeBand.MinorSuspected,
        "unknown" => AgeBand.Unknown,
        _ => null,
    };

    public static string AgeSourceName(AgeSource source) => source == AgeSource.User ? "user" : "estimated";

    public static string Stage(ConversationStage stage) => stage switch
    {
        ConversationStage.Icebreaker => "icebreaker",
        ConversationStage.WarmingUp => "warming_up",
        ConversationStage.Flowing => "flowing",
        ConversationStage.Cooling => "cooling",
        ConversationStage.Planning => "planning",
        _ => "none",
    };

    public static ConversationStage? ParseStage(string? value) => value switch
    {
        "icebreaker" => ConversationStage.Icebreaker,
        "warming_up" => ConversationStage.WarmingUp,
        "flowing" => ConversationStage.Flowing,
        "cooling" => ConversationStage.Cooling,
        "planning" => ConversationStage.Planning,
        "none" => ConversationStage.None,
        _ => null,
    };

    public static string Signal(OtherPartySignal signal) => signal switch
    {
        OtherPartySignal.Engaged => "engaged",
        OtherPartySignal.Neutral => "neutral",
        OtherPartySignal.Disinterested => "disinterested",
        OtherPartySignal.Uncomfortable => "uncomfortable",
        OtherPartySignal.Boundary => "boundary",
        _ => "unknown",
    };

    public static OtherPartySignal? ParseSignal(string? value) => value switch
    {
        "engaged" => OtherPartySignal.Engaged,
        "neutral" => OtherPartySignal.Neutral,
        "disinterested" => OtherPartySignal.Disinterested,
        "uncomfortable" => OtherPartySignal.Uncomfortable,
        "boundary" => OtherPartySignal.Boundary,
        "unknown" => OtherPartySignal.Unknown,
        _ => null,
    };

    public static RefineAction? ParseAction(string? value) => value switch
    {
        "regenerate" => RefineAction.Regenerate,
        "more_flirty" => RefineAction.MoreFlirty,
        "more_distant" => RefineAction.MoreDistant,
        "more_friendly" => RefineAction.MoreFriendly,
        "more_bold" => RefineAction.MoreBold,
        _ => null,
    };

    public static string Action(RefineAction action) => action switch
    {
        RefineAction.Regenerate => "regenerate",
        RefineAction.MoreFlirty => "more_flirty",
        RefineAction.MoreDistant => "more_distant",
        RefineAction.MoreFriendly => "more_friendly",
        _ => "more_bold",
    };
}
