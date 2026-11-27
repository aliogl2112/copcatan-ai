using System.Collections.Concurrent;
using Copcatan.Suggestions.Application.Llm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

namespace Copcatan.Suggestions.Infrastructure.Ai;

/// <summary>
/// §4.1: model başına timeout → circuit breaker → jitter'lı retry; birincil model düşerse yedek model.
/// Model adları her çağrıda <see cref="AiRuntime"/>'dan okunur (uzaktan config). İçerik loglanmaz; yalnızca model ve sonuç türü.
/// </summary>
internal sealed partial class ResilientVisionLlmClient(
    ILlmModelClient inner, AiRuntime runtime, IOptionsMonitor<AiOptions> options, TimeProvider time, ILogger<ResilientVisionLlmClient> logger)
    : IVisionLlmClient
{
    private readonly ConcurrentDictionary<string, ResiliencePipeline<LlmResponse>> _pipelines = new(StringComparer.Ordinal);

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var settings = await runtime.GetAsync(cancellationToken).ConfigureAwait(false);
        var primary = request.Model ?? settings.PrimaryModel;
        try
        {
            return await RunAsync(primary, request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsModelFailure(ex) && !string.Equals(settings.FallbackModel, primary, StringComparison.Ordinal))
        {
            LogFallback(logger, primary, ex.GetType().Name);
        }

        try
        {
            return await RunAsync(settings.FallbackModel, request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsModelFailure(ex))
        {
            LogUnavailable(logger, ex.GetType().Name);
            throw new LlmUnavailableException("Birincil ve yedek model yanıt vermedi.", ex);
        }
    }

    private ValueTask<LlmResponse> RunAsync(string model, LlmRequest request, CancellationToken cancellationToken) =>
        _pipelines.GetOrAdd(model, Build).ExecuteAsync(
            static async (state, ct) => await state.inner.InvokeAsync(state.model, state.request, ct).ConfigureAwait(false),
            (inner, model, request),
            cancellationToken);

    private ResiliencePipeline<LlmResponse> Build(string model)
    {
        var o = options.CurrentValue;
        var transient = new PredicateBuilder<LlmResponse>().Handle<LlmTransientException>().Handle<TimeoutRejectedException>();
        return new ResiliencePipelineBuilder<LlmResponse> { TimeProvider = time }
            .AddRetry(new RetryStrategyOptions<LlmResponse>
            {
                ShouldHandle = transient,
                MaxRetryAttempts = Math.Max(0, o.TransientRetries),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(300),
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions<LlmResponse>
            {
                ShouldHandle = transient,
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = o.CircuitBreakDuration,
            })
            .AddTimeout(o.AttemptTimeout)
            .Build();
    }

    private static bool IsModelFailure(Exception ex) =>
        ex is LlmTransientException or LlmModelException or TimeoutRejectedException or BrokenCircuitException;

    [LoggerMessage(Level = LogLevel.Warning, Message = "LLM birincil model {Model} kullanılamadı ({Error}); yedek modele geçildi")]
    private static partial void LogFallback(ILogger logger, string model, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "LLM kullanılamıyor ({Error})")]
    private static partial void LogUnavailable(ILogger logger, string error);
}
