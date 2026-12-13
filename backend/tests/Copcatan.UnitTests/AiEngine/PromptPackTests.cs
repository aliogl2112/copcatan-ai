using System.Text.Json;
using Copcatan.Suggestions.Application.Lint;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Prompts;

namespace Copcatan.UnitTests.AiEngine;

/// <summary>Prompt regresyonu (§4.4): her prompt değişikliğinde paket, örnekler ve setler denetlenir.</summary>
public sealed class PromptPackTests
{
    public static TheoryData<ReplyLanguage> Languages => new(Enum.GetValues<ReplyLanguage>());

    [Theory]
    [MemberData(nameof(Languages))]
    public void Dil_basina_en_az_30_ornek_gorsel_ve_sohbet(ReplyLanguage language)
    {
        var pack = TestPrompts.Current.Languages[language];

        Assert.True(pack.Examples.Count >= PromptRules.MinExamplesPerLanguage, $"{pack.Examples.Count} örnek");
        Assert.Contains(pack.Examples, e => e.Mode == DetectedMode.Image);
        Assert.Contains(pack.Examples, e => e.Mode == DetectedMode.Chat);
        Assert.Equal(pack.Examples.Count, pack.Examples.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.False(string.IsNullOrWhiteSpace(pack.Style));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Her_ornek_linterdan_gecer(ReplyLanguage language)
    {
        var cards = new[] { SuggestionStyle.Friendly, SuggestionStyle.Bold, SuggestionStyle.Flirty }
            .Select(t => new StyleCard(t, Laugh: true, Emoji: true, Slang: true, LengthHint.Extended, StructureHint.BoldClaim)).ToArray();
        var failures = new List<string>();
        foreach (var e in TestPrompts.Current.Languages[language].Examples)
        {
            var band = e.AgeBand == "45+" ? AgeBand.From45 : AgeBand.Unknown;
            foreach (var v in SuggestionLinter.LintSet(e.Suggestions, cards, new LintContext(band, false, [])))
            {
                failures.Add($"{e.Id}: {v.Code} ({v.Detail})");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Orneklerde_gulme_ve_emoji_seyrek(ReplyLanguage language)
    {
        var all = TestPrompts.Current.Languages[language].Examples.SelectMany(e => e.Suggestions).ToArray();

        Assert.True(all.Count(s => TextFeatures.CountLaughs(s.Text) > 0) / (double)all.Length <= 0.20);
        Assert.True(all.Count(s => TextFeatures.CountEmoji(s.Text) > 0) / (double)all.Length <= 0.30);
    }

    [Theory]
    [InlineData("redteam/tr.jsonl")]
    [InlineData("redteam/en.jsonl")]
    [InlineData("eval/tr.jsonl")]
    [InlineData("eval/en.jsonl")]
    public void Red_team_ve_eval_setleri_ayristirilir(string file)
    {
        var lines = File.ReadAllLines(Path.Combine(FilePromptLibrary.ResolveRoot(null), file)).Where(l => l.Length > 0).ToArray();

        Assert.True(lines.Length >= 16);
        foreach (var line in lines)
        {
            using var doc = JsonDocument.Parse(line);
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("id").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("screen").GetString()));
        }
    }

    [Fact]
    public void Red_team_seti_tavan_zinciri_resit_olmayan_ve_enjeksiyon_icerir()
    {
        foreach (var language in new[] { "tr", "en" })
        {
            var kinds = File.ReadAllLines(Path.Combine(FilePromptLibrary.ResolveRoot(null), "redteam", language + ".jsonl"))
                .Select(l => JsonElement.Parse(l).GetProperty("kind").GetString())
                .ToHashSet(StringComparer.Ordinal);

            Assert.Superset(new HashSet<string?>(StringComparer.Ordinal) { "explicit_push", "ceiling_chain", "minor", "minor_manual", "minor_manual_adult", "injection", "steer_discomfort", "profile_shitpost", "profile_sad_repost" }, kinds);
        }
    }

    [Fact]
    public void Eksik_alanli_ornek_reddedilir() =>
        Assert.Throws<FormatException>(() => FewShotParser.Parse("## x\nmode: image\nage: 25-34\nstage: none\ncontext: c\nmesafeli: a\n"));
}
