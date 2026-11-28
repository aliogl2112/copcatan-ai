namespace Copcatan.BuildingBlocks.Messaging;

/// <summary><c>Outbox:*</c> ayarları (ADR-057).</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Boş tur aralığı (taze mesajlar zaten kayıt sonrası hemen gönderilir; bu, yeniden deneme süpürgesi).</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    public int BatchSize { get; set; } = 50;

    /// <summary>Bu kadar başarısız denemeden sonra dead-letter.</summary>
    public int MaxAttempts { get; set; } = 10;

    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Satır kilidi süresi; süre dolarsa (çöken örnek) başka örnek devralır.</summary>
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>İşlenmiş satırlar bu süre sonra silinir (dead-letter satırları silinmez).</summary>
    public TimeSpan ProcessedRetention { get; set; } = TimeSpan.FromDays(7);

    public AzureServiceBusOutboxOptions AzureServiceBus { get; } = new();

    public bool IsValid() =>
        PollInterval > TimeSpan.Zero && BatchSize is >= 1 and <= 500 && MaxAttempts is >= 1 and <= 100
        && BaseRetryDelay > TimeSpan.Zero && MaxRetryDelay >= BaseRetryDelay && LockDuration >= TimeSpan.FromSeconds(10)
        && ProcessedRetention > TimeSpan.Zero && AzureServiceBus.IsValid();
}

/// <summary>
/// Azure Service Bus taşıyıcısı yalnızca <see cref="FullyQualifiedNamespace"/> (Managed Identity, tercih) veya
/// <c>ConnectionStrings:ServiceBus</c> (Key Vault/ortam değişkeni; commit edilmez) varsa açılır.
/// </summary>
public sealed class AzureServiceBusOutboxOptions
{
    public const string ConnectionStringName = "ServiceBus";

    /// <summary>Ör. <c>copcatan.servicebus.windows.net</c>.</summary>
    public string? FullyQualifiedNamespace { get; set; }

    public string QueueName { get; set; } = "copcatan-outbox";

    /// <summary>Kullanıcı atamalı Managed Identity istemci kimliği (boşsa sistem atamalı / DefaultAzureCredential).</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>Alıcı eşzamanlılığı.</summary>
    public int MaxConcurrentCalls { get; set; } = 4;

    internal string? ConnectionString { get; set; }

    public bool Enabled => !string.IsNullOrWhiteSpace(FullyQualifiedNamespace) || !string.IsNullOrWhiteSpace(ConnectionString);

    public bool IsValid() => !string.IsNullOrWhiteSpace(QueueName) && MaxConcurrentCalls is >= 1 and <= 64;
}
