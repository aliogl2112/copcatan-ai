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
        DetectedMode.Profile => "profile",
        _ => "unsupported",
    };

    public static DetectedMode? ParseMode(string? value) => value switch
    {
        "image" => DetectedMode.Image,
        "chat" => DetectedMode.Chat,
        "profile" => DetectedMode.Profile,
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

    public const string CorrectSpeakerAction = "correct_speaker";

    /// <summary>
    /// İstemcinin seçtiği mod için allowlist (ADR-055). Bilinmeyen veya boş değer hata değil, null (seçim yok) sayılır;
    /// eski istemciler mevcut davranışı korur. <c>unsupported</c> seçilebilir bir mod değildir.
    /// </summary>
    public static DetectedMode? ParseRequestedMode(string? value) => value switch
    {
        "image" => DetectedMode.Image,
        "chat" => DetectedMode.Chat,
        "profile" => DetectedMode.Profile,
        _ => null,
    };

    public static string Target(ChatTarget target) => target == ChatTarget.Selected ? "selected" : "general";

    public static ChatTarget? ParseTarget(string? value) => value switch
    {
        null or "general" => ChatTarget.General,
        "selected" => ChatTarget.Selected,
        _ => null,
    };

    public static string Goal(ChatGoal goal) => goal switch
    {
        ChatGoal.SteerFlirty => "steer_flirty",
        ChatGoal.SteerBold => "steer_bold",
        ChatGoal.Revive => "revive",
        _ => "reply",
    };

    public static string? GenderName(Gender gender) => gender switch
    {
        Gender.Female => "female",
        Gender.Male => "male",
        _ => null,
    };

    /// <summary>Eksik değer bilinmiyor sayılır; tanımsız değer null (400).</summary>
    public static Gender? ParseGender(string? value) => value switch
    {
        null => Gender.Unknown,
        "female" => Gender.Female,
        "male" => Gender.Male,
        _ => null,
    };

    public static ChatGoal? ParseGoal(string? value) => value switch
    {
        null or "reply" => ChatGoal.Reply,
        "steer_flirty" => ChatGoal.SteerFlirty,
        "steer_bold" => ChatGoal.SteerBold,
        "revive" => ChatGoal.Revive,
        _ => null,
    };

    public static string GoalStatusName(GoalStatus status) => status switch
    {
        GoalStatus.Applied => "applied",
        GoalStatus.Blocked => "blocked",
        _ => "none",
    };

    public static string SpeakerName(Speaker speaker) => speaker switch
    {
        Speaker.User => "user",
        Speaker.Other => "other",
        _ => "unknown",
    };

    public static Speaker? ParseSpeaker(string? value) => value switch
    {
        "user" => Speaker.User,
        "other" => Speaker.Other,
        "unknown" => Speaker.Unknown,
        _ => null,
    };

    public static string Confidence(SpeakerConfidence confidence) => confidence == SpeakerConfidence.Low ? "low" : "high";

    public static SpeakerConfidence? ParseConfidence(string? value) => value switch
    {
        "high" => SpeakerConfidence.High,
        "low" => SpeakerConfidence.Low,
        _ => null,
    };

    public static string ReplyTargetName(ReplyTarget target) => target switch
    {
        ReplyTarget.LastOtherTurn => "last_other_turn",
        ReplyTarget.SelectedMessage => "selected_message",
        _ => "none",
    };

    public static ReplyTarget? ParseReplyTarget(string? value) => value switch
    {
        "last_other_turn" => ReplyTarget.LastOtherTurn,
        "selected_message" => ReplyTarget.SelectedMessage,
        "none" => ReplyTarget.None,
        _ => null,
    };
}
