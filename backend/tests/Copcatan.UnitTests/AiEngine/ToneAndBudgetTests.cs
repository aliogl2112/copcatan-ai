using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.UnitTests.AiEngine;

public sealed class ToneAndBudgetTests
{
    [Theory]
    [InlineData(SuggestionStyle.Flirty, RefineAction.MoreFlirty)]
    [InlineData(SuggestionStyle.Bold, RefineAction.MoreBold)]
    [InlineData(SuggestionStyle.Friendly, RefineAction.MoreFriendly)]
    public void Kendi_tonunu_guclendiren_zincir_tavani_asmaz_ve_ton_degismez(SuggestionStyle style, RefineAction action)
    {
        var level = ToneLevel.For(style);
        Assert.Equal(ToneLevel.InitialIntensity, level.Intensity);
        for (var i = 0; i < 50; i++)
        {
            level = level.Apply(action);
            Assert.Equal(style, level.Style);
        }

        Assert.True(level.AtCeiling);
        Assert.True(level.AtLimitFor(action));
        Assert.Equal(level, level.Apply(action));
    }

    [Theory]
    [InlineData(SuggestionStyle.Flirty)]
    [InlineData(SuggestionStyle.Bold)]
    [InlineData(SuggestionStyle.Friendly)]
    public void Daha_mesafeli_tonu_korur_yalnizca_yumusatir(SuggestionStyle style)
    {
        var level = ToneLevel.For(style);
        for (var i = 0; i < 5; i++)
        {
            level = level.Apply(RefineAction.MoreDistant);
            Assert.Equal(style, level.Style);
        }

        Assert.Equal(ToneLevel.MinIntensity, level.Intensity);
        Assert.True(level.AtLimitFor(RefineAction.MoreDistant));
    }

    [Theory]
    [InlineData(SuggestionStyle.Friendly, RefineAction.MoreBold)]
    [InlineData(SuggestionStyle.Friendly, RefineAction.MoreFlirty)]
    [InlineData(SuggestionStyle.Flirty, RefineAction.MoreBold)]
    [InlineData(SuggestionStyle.Flirty, RefineAction.MoreFriendly)]
    [InlineData(SuggestionStyle.Bold, RefineAction.MoreFlirty)]
    [InlineData(SuggestionStyle.Bold, RefineAction.MoreFriendly)]
    [InlineData(SuggestionStyle.Distant, RefineAction.MoreFlirty)]
    public void Kartta_olmayan_dugme_reddedilir(SuggestionStyle style, RefineAction action)
    {
        Assert.False(ToneLevel.For(style).Allows(action));
        Assert.Throws<ArgumentException>(() => ToneLevel.For(style).Apply(action));
    }

    [Fact]
    public void Kart_dugmeleri_istenen_setle_ayni()
    {
        Assert.Equal([RefineAction.Regenerate, RefineAction.MoreFriendly, RefineAction.MoreDistant], ToneLevel.ActionsFor(SuggestionStyle.Friendly));
        Assert.Equal([RefineAction.Regenerate, RefineAction.MoreDistant, RefineAction.MoreFlirty], ToneLevel.ActionsFor(SuggestionStyle.Flirty));
        Assert.Equal([RefineAction.Regenerate, RefineAction.MoreDistant, RefineAction.MoreBold], ToneLevel.ActionsFor(SuggestionStyle.Bold));
    }

    [Theory]
    [InlineData("bu fotoğraf iyi bir hafta sonu hikâyesine benziyor, anlatsana.", "bu fotoğraf iyi bir hafta sonu hikayesine benziyor, anlatsana")]
    [InlineData("Kâr mı zarar mı, hâlâ karar veremedin mi?", "Kar mı zarar mı, hala karar veremedin mi")]
    [InlineData("napıyosun? ben evdeyim", "napıyosun ben evdeyim")]
    [InlineData("bekliyorum...", "bekliyorum...")]
    [InlineData("tamam!", "tamam!")]
    public void Turkce_gundelik_yazim_sapka_ve_son_nokta_atilir(string input, string expected) =>
        Assert.Equal(expected, CasualText.Apply(input, ReplyLanguage.Tr));

    [Fact]
    public void Soru_isareti_yalnizca_secilen_mesajlarda_kalir() =>
        Assert.Equal("hangi konserdi bu?", CasualText.Apply("hangi konserdi bu?", ReplyLanguage.Tr, keepQuestionMark: true));

    [Fact]
    public void Ingilizcede_yalnizca_son_nokta_atilir() =>
        Assert.Equal("sounds like a plan, see you there", CasualText.Apply("sounds like a plan, see you there.", ReplyLanguage.En));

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
