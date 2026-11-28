using System.Text.Json;
using Copcatan.BuildingBlocks.Messaging;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>Outbox yükü: RTDN mesaj kimliği + token özeti (hex). Ham token outbox'a/kuyruğa girmez.</summary>
internal sealed record PurchaseVoidedMessage(string MessageId, string PurchaseTokenHash)
{
    public const string Type = "billing.purchase_voided";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public static PurchaseVoidedMessage Parse(string payload) =>
        JsonSerializer.Deserialize<PurchaseVoidedMessage>(payload, Json) ?? throw new JsonException("Boş yük.");
}

/// <summary>
/// RTDN void tüketicisi (ADR-057). İdempotent: iade defteri referansla tekil; <see cref="PurchaseEvent"/> işlendi olarak
/// işaretlenir. Hata fırlatırsa dağıtıcı üstel geri çekilmeyle yeniden dener.
/// </summary>
internal sealed class PurchaseVoidedHandler(PurchaseService service, SubscriptionsDbContext db, TimeProvider time) : IOutboxMessageHandler
{
    public string Type => PurchaseVoidedMessage.Type;

    public async Task HandleAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var message = PurchaseVoidedMessage.Parse(envelope.Payload);
        var hash = Convert.FromHexString(message.PurchaseTokenHash);
        await service.VoidByHashAsync(hash, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        await db.PurchaseEvents.Where(e => e.MessageId == message.MessageId && e.ProcessedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.ProcessedAt, now), cancellationToken).ConfigureAwait(false);
    }
}
