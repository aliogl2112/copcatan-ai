using System.Security.Cryptography;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Security.Cryptography;

public static class FieldEncryptionSetup
{
    /// <summary>
    /// Kolon şifrelemeyi kaydeder. Anahtar yoksa yalnızca Development/Testing'de geçici (süreç ömürlü) anahtar
    /// üretilir; diğer ortamlarda uygulama açılmaz (ADR-013).
    /// </summary>
    public static IServiceCollection AddCopcatanFieldEncryption(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var allowEphemeral = SecurityEnvironment.AllowsEphemeralKeys(environment);
        services.AddOptions<FieldEncryptionOptions>()
            .Bind(configuration.GetSection(FieldEncryptionOptions.SectionName))
            .Validate(o => allowEphemeral || o.DataKeys.Count > 0, "FieldEncryption:DataKeys tanımlı değil.")
            .Validate(o => allowEphemeral || o.KeyVaultKeyId is not null, "FieldEncryption:KeyVaultKeyId üretimde zorunlu.")
            .Validate(o => allowEphemeral || string.IsNullOrEmpty(o.LocalKek), "FieldEncryption:LocalKek yalnızca yerelde kullanılabilir.")
            .Validate(o => o.DataKeys.Count == 0 || o.DataKeys.Any(k => k.Version == o.ActiveKeyVersion), "FieldEncryption:ActiveKeyVersion DataKeys içinde yok.")
            .Validate(o => o.DataKeys.Count == 0 || !string.IsNullOrEmpty(o.WrappedBlindIndexKey), "FieldEncryption:WrappedBlindIndexKey tanımlı değil.")
            .ValidateOnStart();

        services.AddSingleton<IKeyEncryptionKey>(sp => CreateKek(sp.GetRequiredService<IOptions<FieldEncryptionOptions>>().Value));
        services.AddSingleton<FieldEncryptionKeyRing>();
        services.AddSingleton<IFieldEncryptor, FieldEncryptor>();
        services.AddHostedService<FieldEncryptionKeyRingInitializer>();
        return services;
    }

    private static IKeyEncryptionKey CreateKek(FieldEncryptionOptions options)
    {
        if (options.KeyVaultKeyId is not null)
        {
            return new KeyVaultKeyEncryptionKey(options.KeyVaultKeyId, new DefaultAzureCredential());
        }

        return string.IsNullOrEmpty(options.LocalKek)
            ? new LocalKeyEncryptionKey(RandomNumberGenerator.GetBytes(32))
            : new LocalKeyEncryptionKey(Convert.FromBase64String(options.LocalKek));
    }
}

/// <summary>Açılışta sarılmış DEK'leri KEK ile açar; istek kabul edilmeden önce tamamlanır.</summary>
internal sealed partial class FieldEncryptionKeyRingInitializer(
    FieldEncryptionKeyRing keyRing,
    IKeyEncryptionKey kek,
    IOptions<FieldEncryptionOptions> options,
    ILogger<FieldEncryptionKeyRingInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (o.DataKeys.Count == 0)
        {
            LogEphemeral(logger);
            keyRing.Load(new Dictionary<int, byte[]> { [1] = RandomNumberGenerator.GetBytes(32) }, 1, RandomNumberGenerator.GetBytes(32));
            return;
        }

        var keys = new Dictionary<int, byte[]>();
        foreach (var dataKey in o.DataKeys)
        {
            keys[dataKey.Version] = await kek.UnwrapAsync(Convert.FromBase64String(dataKey.WrappedKey), cancellationToken).ConfigureAwait(false);
        }

        var blindRoot = await kek.UnwrapAsync(Convert.FromBase64String(o.WrappedBlindIndexKey!), cancellationToken).ConfigureAwait(false);
        keyRing.Load(keys, o.ActiveKeyVersion, blindRoot);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kolon şifreleme için geçici anahtar kullanılıyor (yalnızca geliştirme/test); süreç kapanınca şifreli veri çözülemez")]
    private static partial void LogEphemeral(ILogger logger);
}

/// <summary>Geçici anahtara izin verilen ortamlar: yalnızca Development ve Testing.</summary>
public static class SecurityEnvironment
{
    public const string Testing = "Testing";

    public static bool AllowsEphemeralKeys(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return environment.IsDevelopment() || environment.IsEnvironment(Testing);
    }
}
