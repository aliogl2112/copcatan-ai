using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Engine;

public sealed record Suggestion(string Id, SuggestionStyle Tone, string Text);

public sealed record SafetyFlags(bool MinorSuspected, bool ExplicitOrHarmful, bool SensitiveUnrelatedScreen)
{
    public static SafetyFlags None { get; } = new(false, false, false);
}

/// <summary>Token içindeki öneri kaydı: metin değil, yalnızca ton kademesi (ton düzeltme merdiveni için).</summary>
public sealed record SuggestionCard(string Id, int Warmth, int Boldness)
{
    public ToneLevel Level => new(Warmth, Boldness);
}

/// <summary>
/// <c>context_token</c> içeriği (§4.7, §8): ekranın kompakt özeti ve ton kademeleri. Sunucu saklamaz; şifreli ve
/// kullanıcı + cihaza bağlı olarak istemcide yalnızca bellekte durur. Ekran görüntüsü içermez. <c>RefinesUsed</c>: ücretsiz ton
/// düzeltme hakkı sayımı (ADR-038).
/// </summary>
public sealed record SuggestionContext(
    ReplyLanguage Language,
    DetectedMode Mode,
    string Platform,
    AgeBand AgeBand,
    AgeSource AgeSource,
    ConversationStage Stage,
    OtherPartySignal Signal,
    string Summary,
    bool NoLaughOrEmoji,
    IReadOnlyList<SuggestionCard> Cards,
    IReadOnlyList<StyleTrace> History,
    DateTimeOffset ExpiresAt,
    int RefinesUsed = 0);

public enum AnalysisStatus
{
    Ok,

    /// <summary>Karşı taraf reşit değil izlenimi veya 18 altı elle yaş: hiçbir öneri yok (§4.6).</summary>
    MinorSuspected,

    /// <summary>Sohbet/fotoğraf değil veya ilgisiz hassas ekran.</summary>
    Unsupported,

    /// <summary>Sağlayıcı güvenlik reddi; kullanıcıya "kendi sözlerinle yaz" notu.</summary>
    Declined,

    /// <summary>Karşı taraf kesin dille konuşmak istemiyor: hiç öneri yok, uyarı + isteğe bağlı saygılı kapanış (§4.8).</summary>
    Boundary,
}

public sealed record AnalysisResult(
    AnalysisStatus Status,
    DetectedMode Mode,
    string Platform,
    ReplyLanguage Language,
    AgeBand AgeBand,
    AgeSource AgeSource,
    ConversationStage Stage,
    OtherPartySignal Signal,
    IReadOnlyList<Suggestion> Suggestions,
    SafetyFlags Safety,
    string? ExitAdvice,
    bool CeilingNote,
    SuggestionContext? Context);

/// <summary>Analiz girdisi. <c>ScreenText</c> yalnızca offline eval içindir (görsel yerine metin tarifi); <c>History</c> önceki token'dan stil izidir.</summary>
public sealed record AnalyzeInput(
    ReadOnlyMemory<byte>? Image,
    string? ImageMediaType,
    string? ScreenText,
    ReplyLanguage Language,
    bool DetectLanguage,
    int? ManualAge,
    IReadOnlyList<StyleTrace> History);

public sealed record RefineInput(SuggestionContext Context, string SuggestionId, string CurrentText, RefineAction Action);

public enum RefineStatus
{
    Ok,
    Declined,
}

/// <summary>Ton düzeltme sonucu. <c>CeilingReached</c>: "Daha flörtöz" tavandaydı, metin tavanda kalır (§13).</summary>
public sealed record RefineResult(RefineStatus Status, Suggestion? Suggestion, SafetyFlags Safety, bool CeilingNote, bool CeilingReached, SuggestionContext Context);

/// <summary>Deneme hakkı bitti: şemaya veya linter'a uyan çıktı üretilemedi.</summary>
public sealed class SuggestionGenerationException : Exception
{
    public SuggestionGenerationException()
    {
    }

    public SuggestionGenerationException(string message)
        : base(message)
    {
    }

    public SuggestionGenerationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class SuggestionEngineOptions
{
    public const int MaxAttempts = 3;

    public TimeSpan ContextLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public int MaxOutputTokens { get; set; } = 4096;

    public int MaxSummaryLength { get; set; } = 600;

    public int MaxCurrentTextLength { get; set; } = 500;

    public StyleBudgetOptions StyleBudget { get; } = new();
}
