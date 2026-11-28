using System.Collections.Concurrent;
using Copcatan.BuildingBlocks.Messaging;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Copcatan.IntegrationTests;

/// <summary>
/// Outbox dağıtıcısı gerçek SQL Server'da (ADR-057): geri çekilme, dead-letter, eşzamanlı örneklerde tekil gönderim.
/// Test satırları uzak gelecekte (2100) yazılır; uygulamanın kendi arka plan dağıtıcısı (gerçek saat) bunlara dokunmaz.
/// </summary>
public sealed class OutboxTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset FarFuture() => new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, 1_000_000));

    private static OutboxProcessor Processor(IOutboxTransport transport, TimeProvider time, OutboxOptions options) =>
        new(transport, new StaticOptions(options), time, NullLogger<OutboxProcessor>.Instance);

    private SubscriptionsDbContext Db(out AsyncServiceScope scope)
    {
        scope = fixture.Factory.Services.CreateAsyncScope();
        return scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
    }

    private async Task<Guid> InsertAsync(string type, DateTimeOffset now)
    {
        var db = Db(out var scope);
        await using (scope)
        {
            var message = OutboxMessage.Create(type, "{\"n\":1}", now);
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync(Ct);
            return message.Id;
        }
    }

    private async Task<OutboxMessage> ReadAsync(Guid id)
    {
        var db = Db(out var scope);
        await using (scope)
        {
            return await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, Ct);
        }
    }

    private async Task<int> ProcessAsync(OutboxProcessor processor, Guid? id)
    {
        var db = Db(out var scope);
        await using (scope)
        {
            return await processor.ProcessAsync(db, id, Ct);
        }
    }

    [Fact]
    public async Task Basarisiz_gonderim_geri_cekilir_sinirda_dead_letter_olur()
    {
        var start = FarFuture();
        var time = new MutableTime(start);
        var id = await InsertAsync("test.failing", start);
        var transport = new CountingTransport(fail: true);
        var options = new OutboxOptions { MaxAttempts = 3, BaseRetryDelay = TimeSpan.FromSeconds(10), MaxRetryDelay = TimeSpan.FromMinutes(1) };
        var processor = Processor(transport, time, options);

        Assert.Equal(1, await ProcessAsync(processor, id));
        var first = await ReadAsync(id);
        Assert.Equal(1, first.Attempts);
        Assert.Equal(start.AddSeconds(10), first.NextAttemptAt);
        Assert.Contains("InvalidOperationException", first.LastError, StringComparison.Ordinal);
        Assert.Null(first.LockToken);

        // Geri çekilme süresi dolmadan tekrar alınmaz.
        Assert.Equal(0, await ProcessAsync(processor, id));
        time.Now = start.AddSeconds(10);
        Assert.Equal(1, await ProcessAsync(processor, id));
        Assert.Equal(start.AddSeconds(30), (await ReadAsync(id)).NextAttemptAt);

        time.Now = start.AddSeconds(30);
        Assert.Equal(1, await ProcessAsync(processor, id));
        var dead = await ReadAsync(id);
        Assert.Equal(3, dead.Attempts);
        Assert.Equal(start.AddSeconds(30), dead.DeadLetteredAt);
        Assert.Null(dead.ProcessedAt);

        // Dead-letter satırı otomatik denenmez.
        time.Now = start.AddDays(1);
        Assert.Equal(0, await ProcessAsync(processor, id));
        Assert.Equal(3, transport.Sent[id]);
    }

    [Fact]
    public async Task Basarili_gonderim_islendi_isaretler_tekrar_gonderilmez()
    {
        var start = FarFuture();
        var time = new MutableTime(start);
        var id = await InsertAsync("test.ok", start);
        var transport = new CountingTransport(fail: false);
        var processor = Processor(transport, time, new OutboxOptions());

        Assert.Equal(1, await ProcessAsync(processor, id));
        Assert.Equal(0, await ProcessAsync(processor, id));
        var done = await ReadAsync(id);
        Assert.Equal(start, done.ProcessedAt);
        Assert.Equal(0, done.Attempts);
        Assert.Equal(1, transport.Sent[id]);
    }

    [Fact]
    public async Task Eszamanli_dagiticilar_ayni_mesaji_iki_kez_gondermez()
    {
        var start = FarFuture();
        var time = new MutableTime(start);
        var ids = new List<Guid>();
        for (var i = 0; i < 30; i++)
        {
            ids.Add(await InsertAsync("test.concurrent", start.AddMilliseconds(-i)));
        }

        // Sınıftaki testler sırayla koşar ve satırlarını son durumda (işlendi/dead-letter) bırakır.
        var transport = new CountingTransport(fail: false, delay: TimeSpan.FromMilliseconds(5));
        var options = new OutboxOptions { BatchSize = 4 };
        var processors = Enumerable.Range(0, 4).Select(_ => Processor(transport, time, options)).ToList();

        await Task.WhenAll(processors.Select(async p =>
        {
            while (await ProcessAsync(p, null) > 0)
            {
            }
        }));

        foreach (var id in ids)
        {
            Assert.True(transport.Sent.TryGetValue(id, out var count), $"{id} gönderilmedi");
            Assert.Equal(1, count);
            Assert.NotNull((await ReadAsync(id)).ProcessedAt);
        }
    }

    [Fact]
    public async Task Kilidi_suresi_dolan_satir_devralinir_eski_tur_sonucu_yazamaz()
    {
        var start = FarFuture();
        var time = new MutableTime(start);
        var id = await InsertAsync("test.lease", start);
        var options = new OutboxOptions { LockDuration = TimeSpan.FromSeconds(30) };

        // İlk örnek satırı alır ve gönderim sırasında "takılır": bu arada kilit süresi dolar, ikinci örnek devralır.
        var second = Processor(new CountingTransport(fail: false), time, options);
        var stalled = new CountingTransport(fail: false, onSend: async () =>
        {
            time.Now = start.AddSeconds(31);
            Assert.Equal(1, await ProcessAsync(second, id));
            time.Now = start.AddSeconds(40);
        });
        Assert.Equal(1, await ProcessAsync(Processor(stalled, time, options), id));

        var row = await ReadAsync(id);
        Assert.Equal(start.AddSeconds(31), row.ProcessedAt); // İkinci örneğin sonucu kalır.
    }

    private sealed class CountingTransport(bool fail, TimeSpan delay = default, Func<Task>? onSend = null) : IOutboxTransport
    {
        public ConcurrentDictionary<Guid, int> Sent { get; } = new();

        public async Task SendAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
        {
            Sent.AddOrUpdate(envelope.Id, 1, (_, c) => c + 1);
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }

            if (onSend is not null)
            {
                await onSend();
            }

            if (fail)
            {
                throw new InvalidOperationException("taşıyıcı kapalı");
            }
        }
    }

    private sealed class MutableTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StaticOptions(OutboxOptions value) : IOptionsMonitor<OutboxOptions>
    {
        public OutboxOptions CurrentValue => value;

        public OutboxOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<OutboxOptions, string?> listener) => null;
    }
}
