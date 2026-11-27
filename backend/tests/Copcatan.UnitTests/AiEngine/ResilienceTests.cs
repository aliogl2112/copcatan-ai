using Copcatan.BuildingBlocks.Configuration;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests.AiEngine;

public sealed class ResilienceTests
{
    private static readonly LlmRequest Request = new("analyze", "s", "u", null, null, "{}", 100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>AiRuntime IAppConfig'i kapsam başına çözer; testte bellek içi yapılandırma scoped kaydedilir.</summary>
    private static AiRuntime Runtime(IAppConfig config, IOptionsMonitor<AiOptions> options)
    {
        var services = new ServiceCollection().AddScoped(_ => config).BuildServiceProvider();
        return new AiRuntime(services.GetRequiredService<IServiceScopeFactory>(), options);
    }

    private static ResilientVisionLlmClient Client(ILlmModelClient inner, Dictionary<string, string>? config = null) =>
        new(inner, Runtime(new MemoryConfig(config ?? []), new Monitor(new AiOptions { TransientRetries = 1 })), new Monitor(new AiOptions { TransientRetries = 1 }),
            TimeProvider.System, NullLogger<ResilientVisionLlmClient>.Instance);

    [Fact]
    public async Task Gecici_hata_ayni_modelde_yeniden_denenir()
    {
        var inner = new FlakyModel(failures: 1);

        var response = await Client(inner).CompleteAsync(Request, Ct);

        Assert.Equal(["claude-opus-5-5", "claude-opus-5-5"], inner.Calls);
        Assert.Equal("claude-opus-5-5", response.Model);
    }

    [Fact]
    public async Task Birincil_model_dusunce_yedek_modele_gecilir()
    {
        var inner = new FlakyModel(failures: 2);

        var response = await Client(inner).CompleteAsync(Request, Ct);

        Assert.Equal("claude-sonnet-5-5", response.Model);
    }

    [Fact]
    public async Task Ikisi_de_duserse_kullanilamaz_hatasi()
    {
        var inner = new FlakyModel(failures: 100);

        await Assert.ThrowsAsync<LlmUnavailableException>(() => Client(inner).CompleteAsync(Request, Ct));
    }

    [Fact]
    public async Task Model_adlari_uzaktan_configten_okunur_gecersiz_deger_yok_sayilir()
    {
        var inner = new FlakyModel(failures: 0);
        var config = new Dictionary<string, string> { [AiConfigKeys.PrimaryModel] = "claude-haiku-5-5", [AiConfigKeys.FallbackModel] = "Kötü Model!" };

        var response = await Client(inner, config).CompleteAsync(Request, Ct);
        var settings = await Runtime(new MemoryConfig(config), new Monitor(new AiOptions())).GetAsync(Ct);

        Assert.Equal("claude-haiku-5-5", response.Model);
        Assert.Equal("claude-sonnet-5-5", settings.FallbackModel);
        Assert.True(settings.Enabled);
        Assert.False((await Runtime(new MemoryConfig(new() { [AiConfigKeys.Enabled] = "false" }), new Monitor(new AiOptions())).GetAsync(Ct)).Enabled);
    }

    private sealed class FlakyModel(int failures) : ILlmModelClient
    {
        public List<string> Calls { get; } = [];

        public Task<LlmResponse> InvokeAsync(string model, LlmRequest request, CancellationToken cancellationToken)
        {
            Calls.Add(model);
            return Calls.Count <= failures
                ? throw new LlmTransientException("geçici")
                : Task.FromResult(new LlmResponse(LlmStopKind.Completed, "{}", model));
        }
    }

    private sealed class MemoryConfig(Dictionary<string, string> values) : IAppConfig
    {
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken) => Task.FromResult(values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value, CancellationToken cancellationToken)
        {
            values[key] = value;
            return Task.CompletedTask;
        }
    }

    private sealed class Monitor(AiOptions value) : IOptionsMonitor<AiOptions>
    {
        public AiOptions CurrentValue => value;

        public AiOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<AiOptions, string?> listener) => null;
    }
}
