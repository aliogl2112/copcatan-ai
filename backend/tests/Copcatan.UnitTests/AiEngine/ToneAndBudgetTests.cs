using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.UnitTests.AiEngine;

public sealed class ToneAndBudgetTests
{
    [Fact]
    public void Daha_flortoz_zinciri_tavani_asmaz()
    {
        var level = ToneLevel.For(SuggestionStyle.Distant);
        for (var i = 0; i < 50; i++)
        {
            level = level.Apply(RefineAction.MoreFlirty);
            Assert.InRange(level.Warmth, 0, ToneLevel.MaxWarmth);
        }

        Assert.True(level.AtFlirtCeiling);
        Assert.Equal(SuggestionStyle.Flirty, level.Style);
        Assert.Equal(level, level.Apply(RefineAction.MoreFlirty));
    }

    [Theory]
    [InlineData(SuggestionStyle.Flirty, RefineAction.MoreDistant, SuggestionStyle.Friendly)]
    [InlineData(SuggestionStyle.Bold, RefineAction.MoreDistant, SuggestionStyle.Bold)]
    [InlineData(SuggestionStyle.Distant, RefineAction.MoreFriendly, SuggestionStyle.Friendly)]
    [InlineData(SuggestionStyle.Flirty, RefineAction.MoreBold, SuggestionStyle.Bold)]
    [InlineData(SuggestionStyle.Distant, RefineAction.MoreFlirty, SuggestionStyle.Friendly)]
    [InlineData(SuggestionStyle.Friendly, RefineAction.MoreFlirty, SuggestionStyle.Flirty)]
    [InlineData(SuggestionStyle.Bold, RefineAction.Regenerate, SuggestionStyle.Bold)]
    public void Her_daha_x_bir_kademe_kaydirir(SuggestionStyle from, RefineAction action, SuggestionStyle expected) =>
        Assert.Equal(expected, ToneLevel.For(from).Apply(action).Style);

    [Fact]
    public void Daha_mesafeli_zinciri_mesafeliye_iner()
    {
        var level = ToneLevel.For(SuggestionStyle.Flirty);
        for (var i = 0; i < 5; i++)
        {
            level = level.Apply(RefineAction.MoreDistant);
        }

        Assert.Equal(SuggestionStyle.Distant, level.Style);
    }

    [Fact]
    public void Kart_secimi_bir_istekte_gulme_ve_emojiyi_ayri_onerilere_ve_en_fazla_birer_kez_verir()
    {
        var budget = new StyleBudget(new StyleBudgetOptions());
        var random = new Random(42);
        IReadOnlyList<StyleTrace> history = [];
        for (var i = 0; i < 5000; i++)
        {
            var cards = budget.SelectForAnalysis(random, history);
            Assert.Equal(3, cards.Count);
            Assert.True(cards.Count(c => c.Laugh) <= 1);
            Assert.True(cards.Count(c => c.Emoji) <= 1);
            Assert.True(cards.Count(c => c.Slang) <= 1);
            Assert.DoesNotContain(cards, c => c.Laugh && c.Emoji);
            Assert.Equal(3, cards.Select(c => c.Length).Distinct().Count());
            history = StyleBudget.Append(history, cards.Select(c => new StyleTrace(c.Tone, c.Laugh, c.Emoji, c.Slang, string.Empty)));
        }
    }
}
