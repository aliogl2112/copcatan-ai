namespace Copcatan.Suggestions.Application.Llm;

/// <summary>
/// Görsel destekli LLM soyutlaması (§4.1). Sağlayıcı ve model altyapıda seçilir (uzaktan config, yedek model,
/// timeout/retry/circuit breaker). Tek çağrı = bağlam çıkarımı + öneriler, yapılandırılmış JSON.
/// İstek ve yanıt loglanmaz, saklanmaz (§8).
/// </summary>
public interface IVisionLlmClient
{
    /// <exception cref="LlmUnavailableException">Birincil ve yedek model yanıt veremedi.</exception>
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// LLM isteği. <c>SystemPrompt</c> sabit ve önbelleklenebilir kısım (kurallar + stil paketi + örnekler); <c>UserText</c> isteğe
/// özgü talimat; <c>Image</c> yalnızca bellekte duran ekran görüntüsü (eval'de null); <c>OutputSchema</c> JSON Schema.
/// <c>Model</c>: birincil model yerine kullanılacak model (ör. profil notları için ucuz model, ADR-039); null ise uzaktan config.
/// </summary>
public sealed record LlmRequest(
    string Purpose,
    string SystemPrompt,
    string UserText,
    ReadOnlyMemory<byte>? Image,
    string? ImageMediaType,
    string OutputSchema,
    int MaxOutputTokens,
    string? Model = null);

public enum LlmStopKind
{
    Completed,

    /// <summary>Sağlayıcının güvenlik sınıflandırıcısı reddetti. Bu üründe güvenlik sinyalidir; yedek modelle aşılmaz.</summary>
    Refused,

    /// <summary>Çıktı sınırına takıldı (JSON yarım).</summary>
    Truncated,
}

public sealed record LlmResponse(LlmStopKind Stop, string? Json, string Model);

public sealed class LlmUnavailableException : Exception
{
    public LlmUnavailableException()
    {
    }

    public LlmUnavailableException(string message)
        : base(message)
    {
    }

    public LlmUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
