namespace Copcatan.Subscriptions.Domain;

/// <summary>
/// Play RTDN (Pub/Sub) bildirimi. <see cref="MessageId"/> benzersizdir: aynı mesaj ikinci kez işlenmez (idempotent consumer).
/// </summary>
public sealed class PurchaseEvent
{
    public const int MessageIdMaxLength = 128;

    private PurchaseEvent()
    {
    }

    public Guid Id { get; private set; }

    public string MessageId { get; private set; } = string.Empty;

    public byte[] PurchaseTokenHash { get; private set; } = [];

    /// <summary>Play <c>notificationType</c> değeri.</summary>
    public int NotificationType { get; private set; }

    public DateTimeOffset EventTime { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public static PurchaseEvent Receive(
        string messageId, byte[] purchaseTokenHash, int notificationType, DateTimeOffset eventTime, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
        if (messageId.Length > MessageIdMaxLength)
        {
            throw new ArgumentException($"Mesaj kimliği en fazla {MessageIdMaxLength} karakter olabilir.", nameof(messageId));
        }

        ArgumentNullException.ThrowIfNull(purchaseTokenHash);
        if (purchaseTokenHash.Length != Subscription.HashLength)
        {
            throw new ArgumentException($"Token özeti {Subscription.HashLength} bayt olmalı.", nameof(purchaseTokenHash));
        }

        return new PurchaseEvent
        {
            MessageId = messageId,
            PurchaseTokenHash = purchaseTokenHash,
            NotificationType = notificationType,
            EventTime = eventTime,
            ReceivedAt = now,
        };
    }

    public void MarkProcessed(DateTimeOffset now) => ProcessedAt ??= now;
}
