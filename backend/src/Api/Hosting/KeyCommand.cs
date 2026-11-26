using System.Security.Cryptography;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Copcatan.Api.Hosting;

/// <summary>
/// <c>generate-data-key</c>: yapılandırılmış KEK (Key Vault) ile sarılmış yeni 32 baytlık DEK üretir ve base64 yazar.
/// Açık anahtar hiçbir yere yazılmaz. Çıktı <c>FieldEncryption:DataKeys</c> listesine yeni sürüm olarak eklenir (ADR-013).
/// </summary>
internal static partial class KeyCommand
{
    public static async Task<int> RunAsync(WebApplication app)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(KeyCommand));
        var options = app.Services.GetRequiredService<IOptions<FieldEncryptionOptions>>().Value;
        if (options.KeyVaultKeyId is null && string.IsNullOrEmpty(options.LocalKek))
        {
            LogNoKek(logger);
            return 1;
        }

        var kek = app.Services.GetRequiredService<IKeyEncryptionKey>();
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            var wrapped = await kek.WrapAsync(key, app.Lifetime.ApplicationStopping);
            // Sarılmış anahtar KEK olmadan işe yaramaz; standart çıktıya yazılır, loga değil.
            await Console.Out.WriteLineAsync(Convert.ToBase64String(wrapped));
            return 0;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "KEK tanımlı değil: FieldEncryption:KeyVaultKeyId veya (yerelde) FieldEncryption:LocalKek gerekli")]
    private static partial void LogNoKek(ILogger logger);
}
