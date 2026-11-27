using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure.Ai;

/// <summary>Bulkhead (§5): örnek başına eşzamanlı LLM çağrısı sınırı; kuyruk yok, dolunca backpressure (429 + Retry-After).</summary>
public sealed class LlmBulkhead(IOptions<AiOptions> options) : IDisposable
{
    private readonly ConcurrencyLimiter _limiter = new(new ConcurrencyLimiterOptions
    {
        PermitLimit = Math.Max(1, options.Value.MaxConcurrentCalls),
        QueueLimit = 0,
    });

    /// <returns>Alınamadıysa <c>null</c>; alınan izin dispose edilerek bırakılır.</returns>
    public RateLimitLease? TryEnter()
    {
        var lease = _limiter.AttemptAcquire();
        if (lease.IsAcquired)
        {
            return lease;
        }

        lease.Dispose();
        return null;
    }

    public void Dispose() => _limiter.Dispose();
}
