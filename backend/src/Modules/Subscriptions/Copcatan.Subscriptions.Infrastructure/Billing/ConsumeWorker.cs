using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>
/// Kredilendi ama Play'de consume edilemedi kalan satın alımları yeniden dener (consume edilmeyen tüketilebilir ürün
/// tekrar satın alınamaz; onaylanmayanı Play 3 gün sonra iade eder). Birden fazla örnekte çalışması zararsızdır.
/// </summary>
internal sealed partial class ConsumeWorker(
    IServiceScopeFactory scopes, IOptionsMonitor<CreditOptions> options, TimeProvider time, ILogger<ConsumeWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.CurrentValue.ConsumeRetryInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    await scope.ServiceProvider.GetRequiredService<PurchaseService>().ConsumePendingAsync(BatchSize, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Consume yeniden deneme turu başarısız")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
