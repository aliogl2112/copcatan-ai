using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>
/// Doğrulama anında onaylanamayan satın alımları 3 günlük pencere boyunca yeniden onaylar (Play onaylanmayanı iade eder).
/// Birden fazla örnekte çalışması zararsızdır: acknowledge idempotenttir, zaten onaylı token durum okumasıyla işaretlenir.
/// </summary>
internal sealed partial class AcknowledgeWorker(
    IServiceScopeFactory scopes, IOptionsMonitor<SubscriptionOptions> options, TimeProvider time, ILogger<AcknowledgeWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.CurrentValue.AcknowledgeRetryInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    await scope.ServiceProvider.GetRequiredService<SubscriptionService>().AcknowledgePendingAsync(BatchSize, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Acknowledge yeniden deneme turu başarısız")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
