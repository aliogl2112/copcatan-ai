using Copcatan.Suggestions.Application.Llm;

namespace Copcatan.Suggestions.Infrastructure.Ai;

/// <summary>Tek modele tek çağrı (sağlayıcı SDK'sı). Dayanıklılık ve model seçimi <see cref="ResilientVisionLlmClient"/>'ta.</summary>
public interface ILlmModelClient
{
    /// <exception cref="LlmTransientException">Yeniden denenebilir (429, 5xx, ağ, zaman aşımı).</exception>
    /// <exception cref="LlmModelException">Bu model kullanılamaz (ör. 404); yedek modele geçilir, yeniden denenmez.</exception>
    Task<LlmResponse> InvokeAsync(string model, LlmRequest request, CancellationToken cancellationToken);
}

public sealed class LlmTransientException : Exception
{
    public LlmTransientException()
    {
    }

    public LlmTransientException(string message)
        : base(message)
    {
    }

    public LlmTransientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class LlmModelException : Exception
{
    public LlmModelException()
    {
    }

    public LlmModelException(string message)
        : base(message)
    {
    }

    public LlmModelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
