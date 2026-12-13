using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Engine;

public sealed record Suggestion(string Id, SuggestionStyle Tone, string Text);

public sealed record SafetyFlags(bool MinorSuspected, bool ExplicitOrHarmful, bool SensitiveUnrelatedScreen)
{
    public static SafetyFlags None { get; } = new(false, false, false);
}

/// <summary>Token içindeki öneri kaydı: metin değil, yalnızca kartın sabit tonu ve yoğunluğu (ADR-061).</summary>
public sealed record SuggestionCard(string Id, SuggestionStyle Style, int Intensity)
{
    public ToneLevel Level => new(Style, Intensity);

    public static SuggestionCard Initial(Suggestion suggestion) => new(suggestion.Id, suggestion.Tone, ToneLevel.InitialIntensity);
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
    int RefinesUsed = 0)
{
    /// <summary>Görünür son sıraların kısaltılmış özeti (en fazla 8); konuşan düzeltmesi bunun üzerinden yapılır (§4.3).</summary>
    public IReadOnlyList<ChatTurn> Turns { get; init; } = [];

    public SpeakerConfidence SpeakerConfidence { get; init; } = SpeakerConfidence.High;

    public ChatTarget Target { get; init; }

    public ChatGoal Goal { get; init; }

    /// <summary>Amaç uygulandı mı; ton düzeltmede aynı yön korunur.</summary>
    public GoalStatus GoalStatus { get; init; }

    /// <summary>Kullanıcının ve karşı tarafın cinsiyeti (ADR-062); ton düzeltmede aynı üslup korunur.</summary>
    public Gender UserGender { get; init; }

    public Gender OtherGender { get; init; }
}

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
    SuggestionContext? Context)
{
    public IReadOnlyList<ChatTurn> Turns { get; init; } = [];

    public SpeakerConfidence SpeakerConfidence { get; init; } = SpeakerConfidence.High;

    public ReplyTarget ReplyTarget { get; init; }

    public ChatGoal Goal { get; init; }

    public GoalStatus GoalStatus { get; init; }
}

/// <summary>Analiz girdisi. <c>ScreenText</c> yalnızca offline eval içindir (görsel yerine metin tarifi); <c>History</c> önceki token'dan stil izidir.</summary>
public sealed record AnalyzeInput(
    ReadOnlyMemory<byte>? Image,
    string? ImageMediaType,
    string? ScreenText,
    ReplyLanguage Language,
    bool DetectLanguage,
    int? ManualAge,
    IReadOnlyList<StyleTrace> History)
{
    public ChatTarget Target { get; init; }

    /// <summary>Yalnızca <see cref="ChatTarget.Selected"/> için: dokunma konumu (görüntü değil).</summary>
    public NormalizedPoint? SelectedPoint { get; init; }

    public ChatGoal Goal { get; init; }

    /// <summary>Panelde elle seçilen cinsiyetler (ADR-062); üslup için.</summary>
    public Gender UserGender { get; init; }

    public Gender OtherGender { get; init; }

    /// <summary>
    /// Kullanıcının panelde seçtiği mod (ADR-055): yalnızca modele ipucu; asıl mod yine ekrandan algılanır
    /// (<c>detected_mode</c>), uyuşmazlıkta arayüz moda geçmeyi önerir (§2). Null: seçim yok veya bilinmeyen değer.
    /// </summary>
    public DetectedMode? RequestedMode { get; init; }

    /// <summary>
    /// Konuşan düzeltmesi (§4.3): ekran yeniden gönderilmez; önceki bağlamın özeti ve kullanıcının düzelttiği sıralar
    /// <c>ScreenText</c> olarak gider, yaş ve amaç önceki bağlamdan gelir.
    /// </summary>
    public SuggestionContext? Correction { get; init; }
}

public sealed record RefineInput(SuggestionContext Context, string SuggestionId, string CurrentText, RefineAction Action);

public enum RefineStatus
{
    Ok,
    Declined,
}

/// <summary>Ton düzeltme sonucu. <c>CeilingReached</c>: düğme sınırdaydı (tavan veya taban), metin aynı kademede yeni açıyla yazıldı (§13).</summary>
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
