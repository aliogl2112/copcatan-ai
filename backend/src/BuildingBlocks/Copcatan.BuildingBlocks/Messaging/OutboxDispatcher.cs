using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Messaging;

/// <summary>
/// Outbox dağıtıcısı (ADR-057). Satırlar <c>UPDLOCK, READPAST</c> ile kilit belirteci (<see cref="OutboxMessage.LockToken"/>)
/// yazılarak sahiplenilir: birden çok örnek aynı satırı aynı anda almaz; kilit süresi dolan satır devralınır. Belirteç
/// eşzamanlılık belirtecidir, kilidi kaybeden tur sonucu yazamaz.
/// </summary>
public sealed partial class OutboxProcessor(
    IOutboxTransport transport, IOptionsMonitor<OutboxOptions> options, TimeProvider time, ILogger<OutboxProcessor> logger)
{
    /// <summary>Bekleyen mesajlardan bir parti işler (<paramref name="onlyId"/> verilirse yalnızca o). İşlenen satır sayısını döner.</summary>
    public async Task<int> ProcessAsync(DbContext db, Guid? onlyId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var settings = options.CurrentValue;
        var token = Guid.NewGuid();
        var now = time.GetUtcNow();
        var claimed = await db.Database.ExecuteSqlRawAsync(
            ClaimSql(db),
            [
                new SqlParameter("@take", onlyId is null ? settings.BatchSize : 1),
                new SqlParameter("@now", now),
                new SqlParameter("@until", now + settings.LockDuration),
                new SqlParameter("@token", token),
                new SqlParameter("@id", System.Data.SqlDbType.UniqueIdentifier) { Value = onlyId is { } id ? id : DBNull.Value },
            ],
            cancellationToken).ConfigureAwait(false);
        if (claimed == 0)
        {
            return 0;
        }

        // Çağıranın izlediği (ör. az önce eklenen) satırlar bayat kilit belirteci taşır; kimlik çözümlemesi onları döndürmesin.
        foreach (var stale in db.ChangeTracker.Entries<OutboxMessage>().Where(e => e.State == EntityState.Unchanged).ToList())
        {
            stale.State = EntityState.Detached;
        }

        var messages = await db.Set<OutboxMessage>().Where(m => m.LockToken == token).OrderBy(m => m.NextAttemptAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var message in messages)
        {
            try
            {
                await transport.SendAsync(OutboxEnvelope.From(message), cancellationToken).ConfigureAwait(false);
                message.MarkProcessed(time.GetUtcNow());
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var dead = message.RecordFailure($"{ex.GetType().Name}: {ex.Message}", time.GetUtcNow(),
                    settings.MaxAttempts, settings.BaseRetryDelay, settings.MaxRetryDelay);
                if (dead)
                {
                    LogDeadLettered(logger, message.Id, message.Type, message.Attempts, ex);
                }
                else
                {
                    LogRetry(logger, message.Id, message.Type, message.Attempts, message.NextAttemptAt, ex);
                }
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                LogLockLost(logger, message.Id);
                db.Entry(message).State = EntityState.Detached;
            }
        }

        return messages.Count;
    }

    /// <summary>Saklama süresi dolan işlenmiş satırları siler; dead-letter satırlarına dokunmaz.</summary>
    public Task<int> PurgeProcessedAsync(DbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var cutoff = time.GetUtcNow() - options.CurrentValue.ProcessedRetention;
        return db.Set<OutboxMessage>().Where(m => m.ProcessedAt != null && m.ProcessedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Şema/tablo adı koddaki modelden gelir (kullanıcı girdisi değil); değerler parametreli.</summary>
    private static string ClaimSql(DbContext db)
    {
        var entity = db.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException($"{db.GetType().Name} modelinde OutboxMessage yok (AddOutboxMessages çağrılmalı).");
        var schema = entity.GetSchema() ?? db.Model.GetDefaultSchema() ?? "dbo";
        var table = entity.GetTableName() ?? OutboxModelBuilderExtensions.TableName;
        return $"""
            WITH batch AS (
                SELECT TOP (@take) [LockToken], [LockedUntil]
                FROM [{schema}].[{table}] WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE [ProcessedAt] IS NULL AND [DeadLetteredAt] IS NULL AND [NextAttemptAt] <= @now
                  AND ([LockedUntil] IS NULL OR [LockedUntil] < @now) AND (@id IS NULL OR [Id] = @id)
                ORDER BY [NextAttemptAt])
            UPDATE batch SET [LockToken] = @token, [LockedUntil] = @until;
            """;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox mesajı gönderilemedi: {Id} {Type}, deneme {Attempts}, sonraki {NextAttemptAt}")]
    private static partial void LogRetry(ILogger logger, Guid id, string type, int attempts, DateTimeOffset nextAttemptAt, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox mesajı dead-letter: {Id} {Type}, {Attempts} deneme")]
    private static partial void LogDeadLettered(ILogger logger, Guid id, string type, int attempts, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox kilidi kaybedildi (başka örnek devraldı): {Id}")]
    private static partial void LogLockLost(ILogger logger, Guid id);
}

/// <summary>Modül DbContext'i başına arka plan süpürgesi: yeniden denemeleri ve kayıt sonrası gönderilemeyenleri işler.</summary>
public sealed partial class OutboxDispatcherService<TContext>(
    IServiceScopeFactory scopes, OutboxProcessor processor, IOptionsMonitor<OutboxOptions> options, TimeProvider time,
    ILogger<OutboxDispatcherService<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastPurge = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            // Önce bekle: açılışta migration (ADR-009, ayrı komut) henüz uygulanmamış olabilir.
            try
            {
                await Task.Delay(options.CurrentValue.PollInterval, time, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    var db = scope.ServiceProvider.GetRequiredService<TContext>();
                    var batch = options.CurrentValue.BatchSize;
                    while (await processor.ProcessAsync(db, null, stoppingToken).ConfigureAwait(false) >= batch)
                    {
                        db.ChangeTracker.Clear();
                    }

                    if (time.GetUtcNow() - lastPurge >= PurgeInterval)
                    {
                        await processor.PurgeProcessedAsync(db, stoppingToken).ConfigureAwait(false);
                        lastPurge = time.GetUtcNow();
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, typeof(TContext).Name, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox turu başarısız ({Context})")]
    private static partial void LogFailed(ILogger logger, string context, Exception exception);
}
