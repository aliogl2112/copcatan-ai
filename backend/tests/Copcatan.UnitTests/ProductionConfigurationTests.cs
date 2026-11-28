using Copcatan.Api.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests;

/// <summary>
/// Ücretli/dış hizmet ayarları sona bırakıldığında üretim sessizce yanlış çalışmaz: eksik zorunlu ayar açılışta
/// (<c>ValidateOnStart</c>) net mesajla durur; Development ve Testing etkilenmez (ADR-059).
/// </summary>
public sealed class ProductionConfigurationTests
{
    /// <summary>Ücretli işler yapılmadan da var olan ayarlar (yerel bağlantı dizgeleri vb.); sır yok.</summary>
    private static readonly Dictionary<string, string?> Base = new()
    {
        ["ConnectionStrings:Copcatan"] = "Server=localhost;Database=copcatan;Integrated Security=true",
        ["ConnectionStrings:Redis"] = "localhost:6379",
    };

    /// <summary>Doğrulamanın baktığı biçimde yer tutucu değerler; anahtar materyali değildir.</summary>
    private static readonly Dictionary<string, string?> PaidSettings = new()
    {
        ["Ai:ApiKey"] = "placeholder",
        ["Suggestions:ContextToken:Keys:0:Kid"] = "k1",
        ["Suggestions:ContextToken:Keys:0:Key"] = "placeholder",
        ["Envelope:Keys:0:Kid"] = "e1",
        ["Envelope:Keys:0:PrivateKeyPem"] = "placeholder",
        ["Envelope:SigningKeyPem"] = "placeholder",
        ["Jwt:SigningKeys:0:Kid"] = "j1",
        ["Jwt:SigningKeys:0:PrivateKeyPem"] = "placeholder",
        ["FieldEncryption:DataKeys:0:Version"] = "1",
        ["FieldEncryption:DataKeys:0:WrappedKey"] = "placeholder",
        ["FieldEncryption:WrappedBlindIndexKey"] = "placeholder",
        ["FieldEncryption:KeyVaultKeyId"] = "https://kv.invalid/keys/kek",
        ["GoogleAuth:ClientIds:0"] = "placeholder.apps.googleusercontent.com",
        ["Credits:Rtdn:Audience"] = "https://api.invalid/v1/billing/rtdn",
        ["Credits:Rtdn:ServiceAccountEmail"] = "rtdn@placeholder.iam.gserviceaccount.com",
    };

    [Fact]
    public void Uretimde_eksik_ucretli_ayarlar_acilisi_tek_tek_adlandirarak_durdurur()
    {
        var error = Assert.ThrowsAny<Exception>(() => Validate(Environments.Production, Base));

        var messages = string.Join('\n', Flatten(error));
        foreach (var key in new[]
                 {
                     "Ai:ApiKey", "Suggestions:ContextToken:Keys", "Envelope:Keys", "Jwt:SigningKeys", "FieldEncryption:DataKeys",
                     "FieldEncryption:KeyVaultKeyId", "GoogleAuth:ClientIds", "Credits:Rtdn:Audience",
                 })
        {
            Assert.Contains(key, messages, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Uretimde_tum_zorunlu_ayarlar_varsa_acilis_dogrulamasi_gecer()
    {
        Validate(Environments.Production, Merge(Base, PaidSettings));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Yerel_ve_test_ortaminda_ucretli_ayar_gerekmez(string environment)
    {
        Validate(environment, Base);
    }

    [Fact]
    public void Stagingde_google_client_id_zorunlu_rtdn_degil()
    {
        var settings = Merge(Base, PaidSettings);
        settings.Remove("Credits:Rtdn:Audience");
        settings.Remove("Credits:Rtdn:ServiceAccountEmail");
        Validate(Environments.Staging, settings);

        settings.Remove("GoogleAuth:ClientIds:0");
        var error = Assert.ThrowsAny<Exception>(() => Validate(Environments.Staging, settings));
        Assert.Contains("GoogleAuth:ClientIds", string.Join('\n', Flatten(error)), StringComparison.Ordinal);
    }

    private static void Validate(string environmentName, Dictionary<string, string?> settings)
    {
        var environment = new TestHostEnvironment(environmentName);
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(ApiDirectory(), "appsettings.json"), optional: false)
            .AddJsonFile(Path.Combine(ApiDirectory(), $"appsettings.{environmentName}.json"), optional: true)
            .AddInMemoryCollection(settings)
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddCopcatanApiServices(configuration, environment);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    private static Dictionary<string, string?> Merge(Dictionary<string, string?> a, Dictionary<string, string?> b)
    {
        var result = new Dictionary<string, string?>(a);
        foreach (var (key, value) in b)
        {
            result[key] = value;
        }

        return result;
    }

    private static IEnumerable<string> Flatten(Exception error) => error switch
    {
        AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flatten),
        OptionsValidationException options => options.Failures,
        _ => [error.Message],
    };

    private static string ApiDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Api");
            if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("backend/src/Api/appsettings.json bulunamadı.");
    }

    private sealed class TestHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "Copcatan.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
