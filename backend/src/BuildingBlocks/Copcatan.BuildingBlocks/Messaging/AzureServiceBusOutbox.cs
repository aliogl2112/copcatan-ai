using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Messaging;

/// <summary>Service Bus istemcisi: namespace verildiyse Managed Identity (tercih), yoksa bağlantı dizesi.</summary>
public sealed class ServiceBusClientHolder : IAsyncDisposable
{
    public ServiceBusClientHolder(IOptions<OutboxOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var asb = options.Value.AzureServiceBus;
        QueueName = asb.QueueName;
        if (!string.IsNullOrWhiteSpace(asb.FullyQualifiedNamespace))
        {
            TokenCredential credential = string.IsNullOrWhiteSpace(asb.ManagedIdentityClientId)
                ? new DefaultAzureCredential()
                : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(asb.ManagedIdentityClientId));
            Client = new ServiceBusClient(asb.FullyQualifiedNamespace, credential);
        }
        else
        {
            Client = new ServiceBusClient(asb.ConnectionString);
        }

        Sender = Client.CreateSender(QueueName);
    }

    public ServiceBusClient Client { get; }

    public ServiceBusSender Sender { get; }

    public string QueueName { get; }

    public async ValueTask DisposeAsync()
    {
        await Sender.DisposeAsync().ConfigureAwait(false);
        await Client.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// Outbox → Service Bus kuyruğu. <c>MessageId</c> outbox kimliğidir (kuyrukta yinelenen algılama açıksa tekrar gönderim elenir).
/// </summary>
public sealed class AzureServiceBusOutboxTransport(ServiceBusClientHolder holder) : IOutboxTransport
{
    public Task SendAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var message = new ServiceBusMessage(BinaryData.FromString(envelope.Payload))
        {
            MessageId = envelope.Id.ToString("N"),
            Subject = envelope.Type,
            ContentType = "application/json",
        };
        message.ApplicationProperties["occurredAt"] = envelope.OccurredAt.ToUnixTimeMilliseconds();
        return holder.Sender.SendMessageAsync(message, cancellationToken);
    }
}

/// <summary>
/// Kuyruk alıcısı: mesajı handler'lara iletir; hata olursa bırakır (abandon), Service Bus <c>MaxDeliveryCount</c> sonrası
/// kendi dead-letter kuyruğuna taşır. Yük loglanmaz.
/// </summary>
public sealed partial class ServiceBusOutboxConsumer(
    ServiceBusClientHolder holder, OutboxHandlerInvoker invoker, IOptions<OutboxOptions> options, ILogger<ServiceBusOutboxConsumer> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var processor = holder.Client.CreateProcessor(holder.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = options.Value.AzureServiceBus.MaxConcurrentCalls,
        });
        await using (processor.ConfigureAwait(false))
        {
            processor.ProcessMessageAsync += HandleAsync;
            processor.ProcessErrorAsync += args =>
            {
                LogReceiveFailed(logger, args.ErrorSource.ToString(), args.Exception);
                return Task.CompletedTask;
            };
            await processor.StartProcessingAsync(stoppingToken).ConfigureAwait(false);
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Kapanış.
            }

            await processor.StopProcessingAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(ProcessMessageEventArgs args)
    {
        var message = args.Message;
        var id = Guid.TryParseExact(message.MessageId, "N", out var parsed) ? parsed : Guid.Empty;
        var occurredAt = message.ApplicationProperties.TryGetValue("occurredAt", out var raw) && raw is long ms
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
            : message.EnqueuedTime;
        var envelope = new OutboxEnvelope(id, message.Subject ?? string.Empty, message.Body.ToString(), occurredAt);
        try
        {
            await invoker.InvokeAsync(envelope, args.CancellationToken).ConfigureAwait(false);
            await args.CompleteMessageAsync(message, args.CancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogHandleFailed(logger, envelope.Type, message.DeliveryCount, ex);
            await args.AbandonMessageAsync(message, cancellationToken: args.CancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Service Bus alıcı hatası ({Source})")]
    private static partial void LogReceiveFailed(ILogger logger, string source, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox mesajı işlenemedi: {Type}, teslim {DeliveryCount}")]
    private static partial void LogHandleFailed(ILogger logger, string type, int deliveryCount, Exception exception);
}
