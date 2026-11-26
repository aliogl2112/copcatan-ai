using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Copcatan.BuildingBlocks.Security;

/// <summary>
/// Kurulum kimliği başlığı. İstemci ilk açılışta rastgele üretir ve Keystore destekli depoda tutar;
/// donanım kimliği değildir. Sunucuda yalnızca şifreli + blind index saklanır.
/// </summary>
public static partial class DeviceIdHeader
{
    public const string Name = "X-Device-Id";

    public static bool TryRead(HttpContext context, out string deviceId)
    {
        ArgumentNullException.ThrowIfNull(context);
        deviceId = context.Request.Headers[Name].ToString();
        return IsValid(deviceId);
    }

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    [GeneratedRegex("^[A-Za-z0-9_-]{16,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex Pattern();
}
