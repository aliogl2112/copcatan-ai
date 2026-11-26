using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Copcatan.BuildingBlocks.Security.Integrity;

public enum PlayIntegrityMode
{
    /// <summary>Token zorunlu ve doğrulanır. Production'da tek geçerli değer.</summary>
    Enforce = 1,

    /// <summary>Yalnızca yerel geliştirme (emülatörde Play Integrity yok).</summary>
    Disabled = 2,
}

public sealed class PlayIntegrityOptions
{
    public const string SectionName = "PlayIntegrity";

    public PlayIntegrityMode Mode { get; set; } = PlayIntegrityMode.Enforce;

    public string PackageName { get; set; } = "ai.copcatan.app";

    /// <summary>Token'ın <c>timestampMillis</c> değerinden itibaren kabul süresi.</summary>
    public TimeSpan MaxTokenAge { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Play'den lisanslı kurulum şartı (yan yükleme reddi).</summary>
    public bool RequireLicensed { get; set; }

    /// <summary>Google servis hesabı JSON'u (sır; Key Vault → ortam değişkeni). Boşsa ADC/workload identity.</summary>
    public string? ServiceAccountJson { get; set; }
}

/// <summary>Play Integrity yanıtının (decodeIntegrityToken) bizim kullandığımız alanları. Loglanmaz.</summary>
public sealed record IntegrityVerdict(
    string? RequestPackageName,
    string? RequestHash,
    long? TimestampMillis,
    string? AppRecognitionVerdict,
    IReadOnlyList<string> DeviceRecognitionVerdicts,
    string? AppLicensingVerdict);

/// <summary>Google'a dış çağrı; testte sahte uygulama ile değiştirilir.</summary>
public interface IPlayIntegrityClient
{
    /// <summary>Token çözülemezse veya Google reddederse <c>null</c>.</summary>
    Task<IntegrityVerdict?> DecodeAsync(string integrityToken, CancellationToken cancellationToken);
}

/// <summary>
/// İsteğe bağlı özet (standard request, §8, ADR-016): <c>base64url(SHA-256("{METHOD}\n{path}\n{deviceId}\n" + gövde))</c>.
/// İstemci aynı değeri <c>requestHash</c> olarak Play Integrity'ye verir; token başka isteğe taşınamaz.
/// </summary>
public static class RequestHash
{
    public static string Compute(string method, string path, string deviceId, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(method);
        var prefix = Encoding.UTF8.GetBytes($"{method.ToUpperInvariant()}\n{path}\n{deviceId}\n");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(prefix);
        hash.AppendData(body);
        return WebEncoders.Base64UrlEncode(hash.GetHashAndReset());
    }
}

public static class IntegrityFailureReasons
{
    public const string Missing = "integrity_missing";
    public const string Invalid = "integrity_invalid";
    public const string PackageMismatch = "integrity_package_mismatch";
    public const string RequestMismatch = "integrity_request_mismatch";
    public const string Stale = "integrity_stale";
    public const string AppUnrecognized = "integrity_app_unrecognized";
    public const string Device = "integrity_device";
    public const string Unlicensed = "integrity_unlicensed";
    public const string Replay = "integrity_replay";
}

/// <summary>Kök, emülatör, yeniden paketlenmiş uygulama ve başka isteğin token'ı reddedilir.</summary>
public static class PlayIntegrityEvaluator
{
    private static readonly TimeSpan FutureSkew = TimeSpan.FromSeconds(30);

    /// <returns>Geçerliyse <c>null</c>; değilse <see cref="IntegrityFailureReasons"/> kodu.</returns>
    public static string? Evaluate(IntegrityVerdict? verdict, string expectedRequestHash, PlayIntegrityOptions options, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (verdict is null)
        {
            return IntegrityFailureReasons.Invalid;
        }

        if (!string.Equals(verdict.RequestPackageName, options.PackageName, StringComparison.Ordinal))
        {
            return IntegrityFailureReasons.PackageMismatch;
        }

        if (verdict.RequestHash is null
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(verdict.RequestHash), Encoding.UTF8.GetBytes(expectedRequestHash)))
        {
            return IntegrityFailureReasons.RequestMismatch;
        }

        if (verdict.TimestampMillis is not { } ts)
        {
            return IntegrityFailureReasons.Stale;
        }

        var issued = DateTimeOffset.FromUnixTimeMilliseconds(ts);
        if (issued > now + FutureSkew || now - issued > options.MaxTokenAge)
        {
            return IntegrityFailureReasons.Stale;
        }

        if (!string.Equals(verdict.AppRecognitionVerdict, "PLAY_RECOGNIZED", StringComparison.Ordinal))
        {
            return IntegrityFailureReasons.AppUnrecognized;
        }

        if (!verdict.DeviceRecognitionVerdicts.Contains("MEETS_DEVICE_INTEGRITY", StringComparer.Ordinal))
        {
            return IntegrityFailureReasons.Device;
        }

        return options.RequireLicensed && !string.Equals(verdict.AppLicensingVerdict, "LICENSED", StringComparison.Ordinal)
            ? IntegrityFailureReasons.Unlicensed
            : null;
    }
}
