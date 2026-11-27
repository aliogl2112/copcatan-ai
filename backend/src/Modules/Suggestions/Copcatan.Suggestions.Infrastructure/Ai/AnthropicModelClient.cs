using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Copcatan.Suggestions.Application.Llm;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure.Ai;

/// <summary>
/// Anthropic Claude (resmi C# SDK, ADR-017). Yapılandırılmış çıktı (<c>output_config.format</c>), sabit sistem kısmında
/// prompt caching, düşük effort. SDK'nın kendi yeniden denemesi kapalı (Polly yönetir). İstek/yanıt loglanmaz.
/// Güvenlik reddi (<c>refusal</c>) bilerek yedek modelle aşılmaz: bu üründe red bir güvenlik sinyalidir.
/// </summary>
internal sealed class AnthropicModelClient : ILlmModelClient, IDisposable
{
    private readonly IAnthropicClient _client;
    private readonly IOptionsMonitor<AiOptions> _options;

    public AnthropicModelClient(IOptionsMonitor<AiOptions> options)
    {
        _options = options;
        var o = options.CurrentValue;
        _client = new AnthropicClient
        {
            ApiKey = o.ApiKey ?? string.Empty,
            MaxRetries = 0,
            Timeout = o.AttemptTimeout,
        };
        if (o.BaseUrl is not null)
        {
            _client = _client.WithOptions(c => c with { BaseUrl = o.BaseUrl.ToString() });
        }
    }

    public async Task<LlmResponse> InvokeAsync(string model, LlmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrEmpty(_options.CurrentValue.ApiKey))
        {
            throw new LlmModelException("Ai:ApiKey tanımlı değil.");
        }

        var content = new List<ContentBlockParam>();
        if (request.Image is { } image && request.ImageMediaType is { } mediaType)
        {
            content.Add(new ImageBlockParam
            {
                Source = new Base64ImageSource { Data = Convert.ToBase64String(image.Span), MediaType = mediaType },
            });
        }

        content.Add(new TextBlockParam { Text = request.UserText });
        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = request.MaxOutputTokens,
            System = new List<TextBlockParam> { new() { Text = request.SystemPrompt, CacheControl = new CacheControlEphemeral() } },
            Messages = [new UserMessageParam { Content = content }],
            OutputConfig = new OutputConfig
            {
                Effort = _options.CurrentValue.Effort,
                Format = new JsonOutputFormat { Schema = Schema(request.OutputSchema) },
            },
        };

        Message message;
        try
        {
            message = await _client.Messages.Create(parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AnthropicRateLimitException or Anthropic5xxException or AnthropicIOException or HttpRequestException)
        {
            throw new LlmTransientException("Sağlayıcı geçici hata döndü.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LlmTransientException("Sağlayıcı zaman aşımı.", ex);
        }
        catch (AnthropicNotFoundException ex)
        {
            throw new LlmModelException("Model bulunamadı.", ex);
        }
        catch (AnthropicApiException ex)
        {
            // 400/401/403/422: içerik veya yapılandırma hatası; mesaj metni istek parçası içerebilir, iletilmez.
            throw new LlmModelException("Sağlayıcı isteği reddetti.", ex);
        }

        var stop = message.StopReason?.Raw();
        if (string.Equals(stop, "refusal", StringComparison.Ordinal))
        {
            return new LlmResponse(LlmStopKind.Refused, null, model);
        }

        var text = new StringBuilder();
        foreach (var block in message.Content)
        {
            if (block.TryPickText(out var t))
            {
                text.Append(t.Text);
            }
        }

        return new LlmResponse(string.Equals(stop, "max_tokens", StringComparison.Ordinal) ? LlmStopKind.Truncated : LlmStopKind.Completed, text.ToString(), model);
    }

    public void Dispose() => _client.Dispose();

    private static Dictionary<string, JsonElement> Schema(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal);
    }
}
