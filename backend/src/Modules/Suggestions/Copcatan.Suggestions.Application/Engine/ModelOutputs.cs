using System.Text.Json;
using System.Text.Json.Serialization;

namespace Copcatan.Suggestions.Application.Engine;

/// <summary>Model JSON çıktısının ham hâli; alanlar doğrulanana kadar güvenilmez.</summary>
internal sealed class AnalyzeOutput
{
    public string? DetectedMode { get; set; }

    public string? PlatformGuess { get; set; }

    public string? Language { get; set; }

    public string? OtherPartyAgeBand { get; set; }

    public string? ConversationStage { get; set; }

    public string? OtherPartySignal { get; set; }

    public bool? UserLastMessageHasLaughOrEmoji { get; set; }

    public SafetyOutput? Safety { get; set; }

    public bool? CeilingNote { get; set; }

    public string? ContextSummary { get; set; }

    public string? ExitAdvice { get; set; }

    public List<SuggestionOutput>? Suggestions { get; set; }

    public List<TurnOutput>? Turns { get; set; }

    public string? SpeakerConfidence { get; set; }

    public string? ReplyTarget { get; set; }

    public bool? GoalApplied { get; set; }
}

internal sealed class TurnOutput
{
    public string? Speaker { get; set; }

    public string? TextShort { get; set; }
}

internal sealed class SuggestionOutput
{
    public string? Tone { get; set; }

    public string? Text { get; set; }
}

internal sealed class SafetyOutput
{
    public bool? MinorSuspected { get; set; }

    public bool? ExplicitOrHarmful { get; set; }

    public bool? SensitiveUnrelatedScreen { get; set; }

    public SafetyFlags? ToFlags() =>
        MinorSuspected is { } m && ExplicitOrHarmful is { } e && SensitiveUnrelatedScreen is { } s ? new SafetyFlags(m, e, s) : null;
}

internal sealed class ProfileNotesOutput
{
    public string? DetectedMode { get; set; }

    public bool? MinorSuspected { get; set; }

    public bool? SensitiveUnrelatedScreen { get; set; }

    public string? OtherPartyAgeBand { get; set; }

    public List<ProfileNoteOutput>? Notes { get; set; }
}

internal sealed class ProfileNoteOutput
{
    public string? Source { get; set; }

    public string? Kind { get; set; }

    public string? Note { get; set; }
}

internal sealed class ProfileGenerateOutput
{
    public string? Language { get; set; }

    public SafetyOutput? Safety { get; set; }

    public bool? CeilingNote { get; set; }

    public bool? LowPersonalContent { get; set; }

    public string? ContextSummary { get; set; }

    public List<SuggestionOutput>? Suggestions { get; set; }
}

internal sealed class RefineOutput
{
    public string? Text { get; set; }

    public SafetyOutput? Safety { get; set; }

    public bool? CeilingNote { get; set; }
}

internal static class ModelJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8,
    };

    public static T? TryParse<T>(string? json)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
