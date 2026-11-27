namespace Copcatan.Suggestions.Infrastructure.Ai;

/// <summary>
/// AI sağlayıcı ayarları (§4.1, §5, ADR-017). Model adları uzaktan config'ten (<see cref="AiConfigKeys"/>) ezilebilir;
/// buradakiler varsayılandır. API anahtarı yalnızca yapılandırmadan (Key Vault → ortam değişkeni) okunur.
/// </summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Kaynak: claude-api skill model tablosu (2026-11-03 önbelleği), <c>docs/versions.md</c>.</summary>
    public string PrimaryModel { get; set; } = "claude-opus-5-5";

    public string FallbackModel { get; set; } = "claude-sonnet-5-5";

    /// <summary>Düşünme derinliği; gecikme hedefi (uçtan uca p95 &lt; 8 sn) için varsayılan düşük.</summary>
    public string Effort { get; set; } = "low";

    public string? ApiKey { get; set; }

    public Uri? BaseUrl { get; set; }

    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Geçici hatada aynı modelde ek deneme (jitter'lı üstel bekleme).</summary>
    public int TransientRetries { get; set; } = 1;

    /// <summary>Örnek başına eşzamanlı LLM çağrısı (bulkhead); dolunca 429 + Retry-After.</summary>
    public int MaxConcurrentCalls { get; set; } = 64;

    public TimeSpan CircuitBreakDuration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Prompt sürümü (<c>prompts/shared/system.{sürüm}.md</c>).</summary>
    public string PromptVersion { get; set; } = "v2";

    /// <summary>Boşsa çalışma dizininden yukarı doğru <c>prompts/</c> aranır (konteynerde <c>/app/prompts</c>).</summary>
    public string? PromptsPath { get; set; }
}

/// <summary>AppConfig anahtarları (ADR-015): kill-switch ve model seçimi, yeniden dağıtım olmadan.</summary>
public static class AiConfigKeys
{
    public const string Enabled = "ai.enabled";
    public const string PrimaryModel = "ai.model.primary";
    public const string FallbackModel = "ai.model.fallback";
}
