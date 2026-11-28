using Copcatan.BuildingBlocks.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.UnitTests;

/// <summary>Outbox (ADR-057): üstel geri çekilme, deneme sınırı/dead-letter, handler eşlemesi, ayar doğrulaması.</summary>
public sealed class OutboxTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Base = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Max = TimeSpan.FromMinutes(1);

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 60)]
    [InlineData(64, 60)]
    [InlineData(int.MaxValue, 60)]
    public void Geri_cekilme_ussel_ve_sinirli(int attempt, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OutboxRetryPolicy.Delay(attempt, Base, Max));

    [Fact]
    public void Gecersiz_deneme_sayisi_reddedilir() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxRetryPolicy.Delay(0, Base, Max));

    [Fact]
    public void Basarisiz_deneme_sonraki_zamani_ileri_atar_sinirda_dead_letter()
    {
        var message = OutboxMessage.Create("test.type", "{}", Now);
        Assert.Equal(Now, message.NextAttemptAt);
        Assert.True(message.IsPending);

        Assert.False(message.RecordFailure("boom", Now, maxAttempts: 3, Base, Max));
        Assert.Equal(1, message.Attempts);
        Assert.Equal(Now + Base, message.NextAttemptAt);
        Assert.Equal("boom", message.LastError);

        Assert.False(message.RecordFailure("boom", Now, 3, Base, Max));
        Assert.Equal(Now + TimeSpan.FromSeconds(10), message.NextAttemptAt);

        Assert.True(message.RecordFailure("son", Now, 3, Base, Max));
        Assert.Equal(3, message.Attempts);
        Assert.Equal(Now, message.DeadLetteredAt);
        Assert.False(message.IsPending);
        Assert.Null(message.LockToken);
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public void Hata_metni_kirpilir_islendi_isareti_kalicidir()
    {
        var message = OutboxMessage.Create("test.type", "{}", Now);
        message.RecordFailure(new string('x', 5000), Now, 10, Base, Max);
        Assert.Equal(OutboxMessage.LastErrorMaxLength, message.LastError!.Length);

        message.MarkProcessed(Now);
        message.MarkProcessed(Now.AddHours(1));
        Assert.Equal(Now, message.ProcessedAt);
        Assert.False(message.IsPending);
    }

    [Fact]
    public void Gecersiz_tur_veya_yuk_reddedilir()
    {
        Assert.Throws<ArgumentException>(() => OutboxMessage.Create("", "{}", Now));
        Assert.Throws<ArgumentException>(() => OutboxMessage.Create(new string('t', OutboxMessage.TypeMaxLength + 1), "{}", Now));
        Assert.Throws<ArgumentException>(() => OutboxMessage.Create("t", new string('p', OutboxMessage.PayloadMaxLength + 1), Now));
    }

    [Fact]
    public async Task Surec_ici_tasiyici_ture_gore_handler_cagirir_handler_yoksa_hata()
    {
        var handler = new RecordingHandler("test.ok");
        var services = new ServiceCollection().AddSingleton<IOutboxMessageHandler>(handler).BuildServiceProvider();
        await using (services)
        {
            var transport = new InProcessOutboxTransport(new OutboxHandlerInvoker(services.GetRequiredService<IServiceScopeFactory>()));
            var envelope = new OutboxEnvelope(Guid.NewGuid(), "test.ok", "{}", Now);
            await transport.SendAsync(envelope, TestContext.Current.CancellationToken);
            Assert.Equal([envelope.Id], handler.Seen);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                transport.SendAsync(envelope with { Type = "test.unknown" }, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public void Ayarlar_dogrulanir_service_bus_yalnizca_ayar_varsa_acik()
    {
        var options = new OutboxOptions();
        Assert.True(options.IsValid());
        Assert.False(options.AzureServiceBus.Enabled);

        options.AzureServiceBus.FullyQualifiedNamespace = "ornek.servicebus.windows.net";
        Assert.True(options.AzureServiceBus.Enabled);

        Assert.False(new OutboxOptions { MaxAttempts = 0 }.IsValid());
        Assert.False(new OutboxOptions { BaseRetryDelay = TimeSpan.FromMinutes(5), MaxRetryDelay = TimeSpan.FromMinutes(1) }.IsValid());
    }

    private sealed class RecordingHandler(string type) : IOutboxMessageHandler
    {
        public List<Guid> Seen { get; } = [];

        public string Type => type;

        public Task HandleAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
        {
            Seen.Add(envelope.Id);
            return Task.CompletedTask;
        }
    }
}
