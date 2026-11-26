using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace Copcatan.Api.Observability;

/// <summary>
/// Log olaylarından hassas veriyi temizler (ADR-010). İki katman:
/// (1) adı hassas olan özellikler (e-posta, görsel, öneri, token...) tamamen gizlenir;
/// (2) diğer metin değerlerinde e-posta, JWT, <c>data:image</c>, uzun base64 ve SQL Server hata
/// metnindeki satır değerleri (duplicate key, truncation, conversion) <c>[REDACTED]</c> ile değiştirilir.
/// İç içe yapılar, diziler ve sözlükler de taranır. Exception metni <see cref="RedactingFormatter"/> ile temizlenir.
/// </summary>
internal sealed partial class SensitiveDataRedactor : ILogEventEnricher
{
    public const string Redacted = "[REDACTED]";
    private const int MaxDepth = 8;

    private static readonly string[] SensitiveNameFragments =
    [
        "email", "e-posta", "eposta", "mail",
        "image", "screenshot", "photo", "picture", "gorsel", "görsel",
        "suggestion", "oneri", "öneri", "prompt", "completion", "reply", "draft",
        "token", "password", "passwd", "secret", "apikey", "api_key", "authorization", "cookie",
        "phone", "telefon", "body", "payload", "ciphertext", "nonce",
        "integrity", "verdict", "credential", "assertion", "googlesubject", "deviceidentifier", "x-device-id",
        "card", "iban",
    ];

    private static readonly LogEventPropertyValue RedactedValue = new ScalarValue(Redacted);

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            var redacted = RedactProperty(name, value, 0);
            if (!ReferenceEquals(redacted, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, redacted));
            }
        }
    }

    internal static bool IsSensitiveName(string name)
    {
        foreach (var fragment in SensitiveNameFragments)
        {
            if (name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Metindeki hassas kalıpları <see cref="Redacted"/> ile değiştirir; kalan bağlam korunur.</summary>
    internal static string Sanitize(string text)
    {
        if (text.Contains("data:image", StringComparison.OrdinalIgnoreCase))
        {
            return Redacted;
        }

        var result = SqlRowValuePattern().Replace(text, m => m.Groups["prefix"].Value + Redacted + m.Groups["suffix"].Value);
        result = EmailPattern().Replace(result, Redacted);
        result = JwtPattern().Replace(result, Redacted);
        return LongBase64Pattern().Replace(result, Redacted);
    }

    private static LogEventPropertyValue RedactProperty(string name, LogEventPropertyValue value, int depth) =>
        IsSensitiveName(name) ? RedactedValue : RedactValue(value, depth);

    private static LogEventPropertyValue RedactValue(LogEventPropertyValue value, int depth)
    {
        if (depth > MaxDepth)
        {
            return RedactedValue;
        }

        switch (value)
        {
            case ScalarValue { Value: string text }:
            {
                var sanitized = Sanitize(text);
                return string.Equals(sanitized, text, StringComparison.Ordinal) ? value : new ScalarValue(sanitized);
            }

            case StructureValue structure:
            {
                var changed = false;
                var properties = new List<LogEventProperty>(structure.Properties.Count);
                foreach (var property in structure.Properties)
                {
                    var redacted = RedactProperty(property.Name, property.Value, depth + 1);
                    changed |= !ReferenceEquals(redacted, property.Value);
                    properties.Add(ReferenceEquals(redacted, property.Value) ? property : new LogEventProperty(property.Name, redacted));
                }

                return changed ? new StructureValue(properties, structure.TypeTag) : value;
            }

            case SequenceValue sequence:
            {
                var elements = sequence.Elements.Select(e => RedactValue(e, depth + 1)).ToList();
                return elements.Where((e, i) => !ReferenceEquals(e, sequence.Elements[i])).Any()
                    ? new SequenceValue(elements)
                    : value;
            }

            case DictionaryValue dictionary:
            {
                var changed = false;
                var entries = new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>(dictionary.Elements.Count);
                foreach (var (key, element) in dictionary.Elements)
                {
                    var redacted = key.Value is string keyName
                        ? RedactProperty(keyName, element, depth + 1)
                        : RedactValue(element, depth + 1);
                    changed |= !ReferenceEquals(redacted, element);
                    entries.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(key, redacted));
                }

                return changed ? new DictionaryValue(entries) : value;
            }

            default:
                return value;
        }
    }

    [GeneratedRegex(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"eyJ[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]+\.[A-Za-z0-9_\-]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex JwtPattern();

    [GeneratedRegex(@"[A-Za-z0-9+/=_\-]{256,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex LongBase64Pattern();

    /// <summary>SQL Server hata 2601/2627 (duplicate key), 2628 (truncation) ve 245 (conversion) satır değerleri.</summary>
    [GeneratedRegex(
        @"(?<prefix>duplicate key value is \()[^\r\n]*?(?<suffix>\)\.)|(?<prefix>Truncated value: ')[^\r\n]*?(?<suffix>'\.)|(?<prefix>converting the \w+ value ')[^\r\n]*?(?<suffix>' to)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 100)]
    private static partial Regex SqlRowValuePattern();
}
