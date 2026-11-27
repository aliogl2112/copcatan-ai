using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Domain;
using Microsoft.Extensions.Options;
using Copcatan.Suggestions.Infrastructure.Ai;

namespace Copcatan.Suggestions.Infrastructure.Prompts;

/// <summary>
/// <c>/prompts</c> klasöründen sürümlü paketi yükler ve doğrular (dil başına ≥ 30 örnek, görsel + sohbet). Eksik veya
/// bozuk paket uygulamayı açmaz (hatalı prompt ile üretim yapılmaz). Dosyalar salt okunur; çalışma anında değişmez.
/// </summary>
public sealed class FilePromptLibrary : IPromptLibrary
{
    private readonly Lazy<PromptPack> _pack;

    public FilePromptLibrary(IOptions<AiOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _pack = new Lazy<PromptPack>(() => Load(ResolveRoot(options.Value.PromptsPath), options.Value.PromptVersion));
    }

    public PromptPack Current => _pack.Value;

    public static PromptPack Load(string root, string version)
    {
        var languages = new Dictionary<ReplyLanguage, LanguagePack>();
        foreach (var language in Enum.GetValues<ReplyLanguage>())
        {
            var dir = Path.Combine(root, language == ReplyLanguage.Tr ? "tr" : "en");
            var examples = FewShotParser.Parse(Read(Path.Combine(dir, $"fewshot.{version}.md")));
            if (examples.Count < PromptRules.MinExamplesPerLanguage
                || !examples.Any(e => e.Mode == DetectedMode.Image) || !examples.Any(e => e.Mode == DetectedMode.Chat))
            {
                throw new InvalidOperationException($"{dir}: en az {PromptRules.MinExamplesPerLanguage} örnek (görsel + sohbet) gerekli.");
            }

            languages[language] = new LanguagePack(language, Read(Path.Combine(dir, "style.md")), examples);
        }

        return new PromptPack(
            version,
            Read(Path.Combine(root, "shared", $"system.{version}.md")),
            Read(Path.Combine(root, "shared", $"refine.{version}.md")),
            languages,
            ReadOptional(Path.Combine(root, "shared", $"profile-notes.{version}.md")),
            ReadOptional(Path.Combine(root, "shared", $"profile.{version}.md")));
    }

    /// <summary>Açık yol → <c>{uygulama}/prompts</c> → çalışma dizininden ve uygulama dizininden yukarı doğru <c>prompts/shared</c>.</summary>
    public static string ResolveRoot(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "prompts");
                if (Directory.Exists(Path.Combine(candidate, "shared")))
                {
                    return candidate;
                }
            }
        }

        throw new DirectoryNotFoundException("prompts/ klasörü bulunamadı; Ai:PromptsPath ayarlayın.");
    }

    /// <summary>Profil promptları v2 ile geldi; eski sürüm paketlerinde yoktur (profil ucu o sürümle çalışmaz).</summary>
    private static string ReadOptional(string path) => File.Exists(path) ? File.ReadAllText(path) : string.Empty;

    private static string Read(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : throw new FileNotFoundException("Prompt dosyası yok.", path);
}
