using System.Globalization;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.Identity.Infrastructure.Auth;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Suggestions.Infrastructure.Ai;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog.Core;

namespace Copcatan.IntegrationTests;

/// <summary>
/// Testing ortamı: geçici JWT ve kolon şifreleme anahtarları, sahte Google JWKS ve sahte Play Integrity
/// sahte Play Developer API, test Pub/Sub imzası ve sahte LLM (dış çağrı yok). Rate limit varsayılan olarak yüksek; sınır testleri kendi ayarını verir.
/// </summary>
public sealed class ApiFactory(
    string connectionString,
    string redisConnectionString,
    int maxRetryCount = 0,
    IReadOnlyDictionary<string, string>? settings = null,
    LogCapture? logCapture = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Development'taki DI doğrulaması testte de açık: singleton'ın scoped servis (DbContext) yakalaması derlemede yakalanır.
        builder.UseDefaultServiceProvider(o =>
        {
            o.ValidateScopes = true;
            o.ValidateOnBuild = true;
        });
        builder.UseSetting("ConnectionStrings:Copcatan", connectionString);
        builder.UseSetting("ConnectionStrings:Redis", redisConnectionString);
        // Test çıktısını sade tutar; beklenen DB hataları Error düzeyinde yine görünür.
        builder.UseSetting("Serilog:MinimumLevel:Default", logCapture is null ? "Warning" : "Debug");
        builder.UseSetting("Database:MaxRetryCount", maxRetryCount.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("GoogleAuth:ClientIds:0", TestGoogle.ClientId);
        builder.UseSetting("PlayIntegrity:Mode", "Enforce");
        builder.UseSetting("PlayIntegrity:PackageName", FakePlayIntegrityClient.PackageName);
        builder.UseSetting("Subscriptions:Rtdn:Audience", TestPubSubKeyProvider.Audience);
        builder.UseSetting("Subscriptions:Rtdn:ServiceAccountEmail", TestPubSubKeyProvider.ServiceAccount);
        foreach (var policy in new[] { "auth", "auth-device", "user", "suggest-analyze", "suggest-refine", "billing" })
        {
            builder.UseSetting($"RateLimiting:Policies:{policy}:PermitLimit", "100000");
        }

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGoogleSigningKeyProvider>();
            services.AddSingleton<IGoogleSigningKeyProvider>(new TestGoogle.KeyProvider());
            services.RemoveAll<IPlayIntegrityClient>();
            services.AddSingleton<IPlayIntegrityClient>(new FakePlayIntegrityClient());
            services.RemoveAll<IPlayDeveloperApi>();
            services.AddSingleton<FakePlayDeveloperApi>();
            services.AddSingleton<IPlayDeveloperApi>(sp => sp.GetRequiredService<FakePlayDeveloperApi>());
            services.RemoveAll<IPubSubSigningKeyProvider>();
            services.AddSingleton<IPubSubSigningKeyProvider>(new TestPubSubKeyProvider());
            services.RemoveAll<ILlmModelClient>();
            services.AddSingleton<ILlmModelClient>(new FakeModelClient());
            configureServices?.Invoke(services);
            if (logCapture is not null)
            {
                services.AddSingleton<ILogEventSink>(logCapture);
            }
        });
    }
}
