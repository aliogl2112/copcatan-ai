namespace Copcatan.Platform.Domain;

/// <summary>
/// PII'siz denetim kaydı (§8, ADR-015). Yalnızca ekleme yapılır; güncellenmez. E-posta, IP, token,
/// cihaz tanımlayıcısı veya serbest metin tutulmaz; kimlikler iç GUID'lerdir.
/// </summary>
public sealed class AuditLogEntry
{
    public const int EventTypeMaxLength = 64;
    public const int ReasonMaxLength = 64;
    public const int TraceIdMaxLength = 32;

    private AuditLogEntry()
    {
    }

    public long Id { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    /// <summary>1 = başarılı, 2 = başarısız.</summary>
    public byte Outcome { get; private set; }

    public Guid? UserId { get; private set; }

    public Guid? DeviceId { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>W3C trace id: log ve izlerle ilişkilendirme.</summary>
    public string? TraceId { get; private set; }

    public static AuditLogEntry Create(
        string eventType, byte outcome, Guid? userId, Guid? deviceId, string? reason, string? traceId, DateTimeOffset now)
    {
        RequireCode(eventType, EventTypeMaxLength, nameof(eventType));
        if (reason is not null)
        {
            RequireCode(reason, ReasonMaxLength, nameof(reason));
        }

        if (outcome is not (1 or 2))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), "Sonuç 1 veya 2 olmalı.");
        }

        return new AuditLogEntry
        {
            EventType = eventType,
            Outcome = outcome,
            UserId = userId,
            DeviceId = deviceId,
            Reason = reason,
            TraceId = traceId is { Length: <= TraceIdMaxLength } ? traceId : null,
            OccurredAt = now,
        };
    }

    /// <summary>Kodlar yalnızca küçük harf, rakam, nokta ve alt çizgi: serbest metin (ve PII) girişi engellenir.</summary>
    private static void RequireCode(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        if (value.Length > maxLength || !value.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_'))
        {
            throw new ArgumentException($"Kod en fazla {maxLength} karakter ve [a-z0-9._] olmalı.", name);
        }
    }
}
