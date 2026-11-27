using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Entitlements;

/// <summary>Premium yetkisi sunucuda hesaplanır, istemciye güvenilmez (§7). Uygulama: Subscriptions modülü.</summary>
public interface IEntitlementService
{
    Task<bool> HasPremiumAsync(Guid userId, CancellationToken cancellationToken);
}

public enum EntitlementMode
{
    /// <summary>Abonelik kaydı zorunlu. Production'da tek geçerli değer.</summary>
    Enforce = 1,

    /// <summary>Yalnızca yerel geliştirme (Play Billing F6'da gelir).</summary>
    AllowAll = 2,
}

public sealed class EntitlementOptions
{
    public const string SectionName = "Entitlements";

    public EntitlementMode Mode { get; set; } = EntitlementMode.Enforce;
}

/// <summary>Uçların kullandığı kapı: kip + abonelik kontrolü.</summary>
public sealed class EntitlementGate(IEntitlementService service, IOptionsMonitor<EntitlementOptions> options)
{
    public const string ErrorCode = "entitlement_required";

    public Task<bool> AllowsAsync(Guid userId, CancellationToken cancellationToken) =>
        options.CurrentValue.Mode == EntitlementMode.AllowAll ? Task.FromResult(true) : service.HasPremiumAsync(userId, cancellationToken);
}

public static class EntitlementSetup
{
    public static IServiceCollection AddCopcatanEntitlements(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var isProduction = environment.IsProduction();
        services.AddOptions<EntitlementOptions>()
            .Bind(configuration.GetSection(EntitlementOptions.SectionName))
            .Validate(o => !isProduction || o.Mode == EntitlementMode.Enforce, "Entitlements:Mode üretimde Enforce olmalı.")
            .ValidateOnStart();
        services.AddSingleton<EntitlementGate>();
        return services;
    }
}
