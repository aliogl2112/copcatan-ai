using System.Buffers.Binary;
using System.Text.Json;

namespace Copcatan.Suggestions.Infrastructure.Endpoints;

/// <summary>Zarf içindeki analiz başlığı. Görsel ayrı ikili bölümde (çifte base64 şişmesi yok).</summary>
/// <remarks>
/// <c>Target</c>: general | selected (§4.3); <c>SelectedPoint</c>: yalnızca selected için 0..1 dokunma konumu (kare değil);
/// <c>Goal</c>: reply | steer_flirty | steer_bold | revive (§4.9). Eksik alanlar general/reply sayılır.
/// </remarks>
public sealed record AnalyzeRequestHeader(
    string? Language, bool DetectLanguage, int? OtherPartyAge, string? PreviousContextToken, string? Target = null, PointDto? SelectedPoint = null, string? Goal = null);

public sealed record PointDto(double X, double Y);

/// <summary><c>Action</c>: ton düğmeleri veya <c>correct_speaker</c> (§4.3; <c>Speaker</c> user | other, son mesajın konuşanı).</summary>
public sealed record RefineRequest(string? ContextToken, string? SuggestionId, string? CurrentText, string? Action, string? Speaker = null);

public sealed record TurnDto(string Speaker, string TextShort);

public sealed record SuggestionDto(string Id, string Tone, string Text);

public sealed record SafetyDto(bool MinorSuspected, bool ExplicitOrHarmful, bool SensitiveUnrelatedScreen);

/// <summary>§4.2 çıktı sözleşmesi (yanıt zarfının içi).</summary>
public sealed record AnalyzeResponse(
    string Status,
    string DetectedMode,
    string PlatformGuess,
    string Language,
    string OtherPartyAgeBand,
    string AgeSource,
    string ConversationStage,
    string OtherPartySignal,
    IReadOnlyList<SuggestionDto> Suggestions,
    SafetyDto Safety,
    string? ExitAdvice,
    bool CeilingNote,
    string? ContextToken,
    int? ContextExpiresIn,
    IReadOnlyList<TurnDto>? Turns = null,
    string SpeakerConfidence = "high",
    string ReplyTarget = "none",
    string Goal = "reply",
    string GoalStatus = "none");

public sealed record RefineResponse(string Status, SuggestionDto? Suggestion, SafetyDto Safety, bool CeilingNote, bool CeilingReached, string ContextToken, int ContextExpiresIn);

/// <summary>
/// Analiz zarfının düz metni: <c>[u32 big-endian başlık uzunluğu][başlık JSON][görsel baytları]</c>.
/// </summary>
public static class AnalyzeFrame
{
    public const int MaxHeaderLength = 16 * 1024;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        MaxDepth = 6,
    };

    public static byte[] Write(AnalyzeRequestHeader header, ReadOnlySpan<byte> image)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(header, Json);
        var buffer = new byte[4 + json.Length + image.Length];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)json.Length);
        json.CopyTo(buffer, 4);
        image.CopyTo(buffer.AsSpan(4 + json.Length));
        return buffer;
    }

    public static bool TryRead(ReadOnlyMemory<byte> frame, out AnalyzeRequestHeader? header, out ReadOnlyMemory<byte> image)
    {
        header = null;
        image = default;
        if (frame.Length < 4)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(frame.Span);
        if (length is 0 or > MaxHeaderLength || length > frame.Length - 4)
        {
            return false;
        }

        try
        {
            header = JsonSerializer.Deserialize<AnalyzeRequestHeader>(frame.Span.Slice(4, (int)length), Json);
        }
        catch (JsonException)
        {
            return false;
        }

        image = frame[(4 + (int)length)..];
        return header is not null;
    }
}
