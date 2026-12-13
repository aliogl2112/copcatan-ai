using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Prompting;

/// <summary>
/// <c>fewshot.vN.md</c> biçimi: her örnek <c>## kimlik</c> başlığıyla başlar, ardından <c>anahtar: değer</c> satırları
/// (mode, age, stage, context, arkadasca, flortoz, curetkar). Diğer satırlar (açıklama) yok sayılır. v1/v2 dosyaları
/// eski ton setiyle (mesafeli) yazıldığı için bu ayrıştırıcıyla yüklenmez; yalnızca tarihçe olarak durur (ADR-061).
/// </summary>
public static class FewShotParser
{
    private static readonly string[] Keys = ["mode", "age", "stage", "context", "arkadasca", "flortoz", "curetkar"];

    public static IReadOnlyList<FewShotExample> Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var result = new List<FewShotExample>();
        string? id = null;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                id = line[3..].Trim();
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (id is null || colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim();
            if (Keys.Contains(key, StringComparer.Ordinal))
            {
                fields[key] = line[(colon + 1)..].Trim();
            }
        }

        Flush();
        return result;

        void Flush()
        {
            if (id is null)
            {
                return;
            }

            var missing = Keys.Where(k => !fields.TryGetValue(k, out var v) || v.Length == 0).ToArray();
            if (missing.Length > 0)
            {
                throw new FormatException($"Örnek '{id}' eksik alan: {string.Join(", ", missing)}");
            }

            var mode = fields["mode"] switch
            {
                "image" => DetectedMode.Image,
                "chat" => DetectedMode.Chat,
                var other => throw new FormatException($"Örnek '{id}' geçersiz mode: {other}"),
            };
            result.Add(new FewShotExample(id, mode, fields["age"], fields["stage"], fields["context"], fields["arkadasca"], fields["flortoz"], fields["curetkar"]));
            fields.Clear();
            id = null;
        }
    }
}
