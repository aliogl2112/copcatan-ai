using System.Text.Json;
using System.Text.RegularExpressions;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Infrastructure.Prompts;

namespace Copcatan.UnitTests.AiEngine;

internal sealed class MutableTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal static class TestPrompts
{
    private static readonly Lazy<PromptPack> Pack = new(() => FilePromptLibrary.Load(FilePromptLibrary.ResolveRoot(null), "v3"));

    public static PromptPack Current => Pack.Value;

    public static IPromptLibrary Library { get; } = new StaticLibrary();

    private sealed class StaticLibrary : IPromptLibrary
    {
        public PromptPack Current => Pack.Value;
    }
}

/// <summary>Sıradaki yanıtları döner; istekleri kaydeder.</summary>
internal sealed class ScriptedLlm(params Func<LlmRequest, LlmResponse>[] steps) : IVisionLlmClient
{
    private int _index;

    public List<LlmRequest> Requests { get; } = [];

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var step = steps[Math.Min(_index++, steps.Length - 1)];
        return Task.FromResult(step(request));
    }

    public static LlmResponse Json(object value) => new(LlmStopKind.Completed, JsonSerializer.Serialize(value), "fake");
}

/// <summary>
/// Stil kartlarına harfiyen uyan sahte model: kart "use" diyorsa gülme/emoji ekler. Stil bütçesinin uçtan uca
/// oranlarını (§13: 1.000 üretim) motorun kendi kart seçimiyle ölçmek için.
/// </summary>
internal sealed partial class CardFollowingLlm(bool userLastHadLaugh = false) : IVisionLlmClient
{
    private static readonly string[] Bases =
    [
        "Bu fotoğraftaki dağ hangisi, rota zor muydu?",
        "bence asıl rehber sensin, haritayı da sen çizmişsindir kesin",
        "Zirvede bir kahve molası verirsek manzarayı bana sen anlatırsın diye umuyorum",
    ];

    private static readonly string[] Openers = ["peki", "aslında", "şimdi", "bak", "tamam", "dur", "hmm", "valla", "yani"];

    private int _call;

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        _call++;
        var suggestions = new List<object>();
        var tones = new[] { "arkadasca", "flortoz", "curetkar" };
        for (var i = 0; i < 3; i++)
        {
            var line = CardLine().Matches(request.UserText).First(m => m.Groups["tone"].Value == tones[i]).Value;
            var text = $"{Openers[_call % Openers.Length]} {Bases[i]}";
            if (!userLastHadLaugh && line.Contains("laughter: use", StringComparison.Ordinal))
            {
                text += " haha";
            }

            if (!userLastHadLaugh && line.Contains("emoji: use", StringComparison.Ordinal))
            {
                text += " 🎶";
            }

            suggestions.Add(new { tone = tones[i], text });
        }

        return Task.FromResult(ScriptedLlm.Json(EngineTests.Output(suggestions, userLastHadLaugh: userLastHadLaugh)));
    }

    [GeneratedRegex(@"^  - (?<tone>arkadasca|flortoz|curetkar): .*$", RegexOptions.Multiline)]
    private static partial Regex CardLine();
}
