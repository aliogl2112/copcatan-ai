using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.BuildingBlocks.Messaging;

/// <summary>Taşıyıcıya giden değişmez mesaj kopyası.</summary>
public sealed record OutboxEnvelope(Guid Id, string Type, string Payload, DateTimeOffset OccurredAt)
{
    public static OutboxEnvelope From(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new OutboxEnvelope(message.Id, message.Type, message.Payload, message.OccurredAt);
    }
}

/// <summary>Outbox taşıyıcısı: süreç içi (varsayılan) veya Azure Service Bus. Hata fırlatırsa dağıtıcı yeniden dener.</summary>
public interface IOutboxTransport
{
    Task SendAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}

/// <summary>Bir mesaj türünü işleyen tüketici. En az bir kez teslim edildiği için idempotent olmalıdır.</summary>
public interface IOutboxMessageHandler
{
    string Type { get; }

    Task HandleAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}

/// <summary>Mesajı yeni bir DI kapsamında türüne kayıtlı handler'lara iletir. Handler yoksa hata (mesaj kaybolmaz, denenir).</summary>
public sealed class OutboxHandlerInvoker(IServiceScopeFactory scopes)
{
    public async Task InvokeAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var handlers = scope.ServiceProvider.GetServices<IOutboxMessageHandler>()
                .Where(h => string.Equals(h.Type, envelope.Type, StringComparison.Ordinal)).ToList();
            if (handlers.Count == 0)
            {
                throw new InvalidOperationException($"'{envelope.Type}' türü için outbox handler kayıtlı değil.");
            }

            foreach (var handler in handlers)
            {
                await handler.HandleAsync(envelope, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Varsayılan taşıyıcı (yerel/CI/tek örnek): handler'ları aynı süreçte çağırır.</summary>
public sealed class InProcessOutboxTransport(OutboxHandlerInvoker invoker) : IOutboxTransport
{
    public Task SendAsync(OutboxEnvelope envelope, CancellationToken cancellationToken) => invoker.InvokeAsync(envelope, cancellationToken);
}
