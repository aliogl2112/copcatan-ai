namespace Copcatan.BuildingBlocks.Messaging;

/// <summary>
/// Outbox satırı (ADR-057): iş verisiyle aynı <c>SaveChanges</c> içinde yazılır, dağıtıcı taşıyıcıya iletir. En az bir kez
/// teslim: tüketici (handler) idempotent olmalı. Yük kişisel veri veya sır taşımaz (yalnızca özet/kimlik).
/// </summary>
public sealed class OutboxMessage
{
    public const int TypeMaxLength = 128;
    public const int PayloadMaxLength = 16 * 1024;
    public const int LastErrorMaxLength = 1024;

    private OutboxMessage()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Mesaj türü (ör. <c>billing.purchase_voided</c>); handler eşlemesi buna göre.</summary>
    public string Type { get; private set; } = string.Empty;

    /// <summary>JSON yük.</summary>
    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>Üstel geri çekilme: bu andan önce tekrar denenmez.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Deneme sınırı aşıldı; otomatik denenmez, operatör inceler.</summary>
    public DateTimeOffset? DeadLetteredAt { get; private set; }

    /// <summary>Satırı tutan dağıtıcı turunun kimliği (eşzamanlılık belirteci).</summary>
    public Guid? LockToken { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    public static OutboxMessage Create(string type, string payload, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        if (type.Length > TypeMaxLength)
        {
            throw new ArgumentException($"Tür en fazla {TypeMaxLength} karakter olabilir.", nameof(type));
        }

        if (payload.Length > PayloadMaxLength)
        {
            throw new ArgumentException($"Yük en fazla {PayloadMaxLength} karakter olabilir.", nameof(payload));
        }

        return new OutboxMessage
        {
            Id = Guid.CreateVersion7(now),
            Type = type,
            Payload = payload,
            OccurredAt = now,
            NextAttemptAt = now,
        };
    }

    public bool IsPending => ProcessedAt is null && DeadLetteredAt is null;

    public void MarkProcessed(DateTimeOffset now)
    {
        ProcessedAt ??= now;
        Release();
    }

    /// <summary>Başarısız denemeyi kaydeder; sınır dolduysa dead-letter işaretler. Dead-letter olduysa true.</summary>
    public bool RecordFailure(string error, DateTimeOffset now, int maxAttempts, TimeSpan baseDelay, TimeSpan maxDelay)
    {
        Attempts++;
        LastError = string.IsNullOrEmpty(error) ? null : error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength];
        Release();
        if (Attempts >= maxAttempts)
        {
            DeadLetteredAt = now;
            return true;
        }

        NextAttemptAt = now + OutboxRetryPolicy.Delay(Attempts, baseDelay, maxDelay);
        return false;
    }

    private void Release()
    {
        LockToken = null;
        LockedUntil = null;
    }
}

/// <summary>Üstel geri çekilme: <c>base * 2^(attempt-1)</c>, <c>max</c> ile sınırlı (taşmaya karşı güvenli).</summary>
public static class OutboxRetryPolicy
{
    public static TimeSpan Delay(int attempt, TimeSpan baseDelay, TimeSpan maxDelay)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attempt);
        var exponent = Math.Min(attempt - 1, 30);
        var ticks = baseDelay.Ticks * (double)(1L << exponent);
        return ticks >= maxDelay.Ticks ? maxDelay : TimeSpan.FromTicks((long)ticks);
    }
}
