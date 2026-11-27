using System.Text.RegularExpressions;
using Copcatan.BuildingBlocks.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure.Ai;

public sealed record AiRuntimeSettings(bool Enabled, string PrimaryModel, string FallbackModel);

/// <summary>
/// Uzaktan kill-switch ve model seçimi (§5): AppConfig değeri varsa ve geçerliyse yapılandırmayı ezer. Singleton'dır;
/// scoped <see cref="IAppConfig"/> (DbContext) her çağrıda kendi kapsamında çözülür (captive dependency yok).
/// </summary>
public sealed partial class AiRuntime(IServiceScopeFactory scopes, IOptionsMonitor<AiOptions> options)
{
    public async Task<AiRuntimeSettings> GetAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await ReadAsync(scope.ServiceProvider.GetRequiredService<IAppConfig>(), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<AiRuntimeSettings> ReadAsync(IAppConfig config, CancellationToken cancellationToken)
    {
        var o = options.CurrentValue;
        var enabled = await config.GetAsync(AiConfigKeys.Enabled, cancellationToken).ConfigureAwait(false);
        var primary = await config.GetAsync(AiConfigKeys.PrimaryModel, cancellationToken).ConfigureAwait(false);
        var fallback = await config.GetAsync(AiConfigKeys.FallbackModel, cancellationToken).ConfigureAwait(false);
        return new AiRuntimeSettings(
            !string.Equals(enabled?.Trim(), "false", StringComparison.OrdinalIgnoreCase),
            Model(primary) ?? o.PrimaryModel,
            Model(fallback) ?? o.FallbackModel);
    }

    private static string? Model(string? value) => value is not null && ModelPattern().IsMatch(value) ? value : null;

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{1,80}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex ModelPattern();
}
