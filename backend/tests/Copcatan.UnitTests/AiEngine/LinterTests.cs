using Copcatan.Suggestions.Application.Lint;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.UnitTests.AiEngine;

public sealed class LinterTests
{
    private static readonly StyleCard Plain = new(SuggestionStyle.Bold, false, false, false, LengthHint.Moderate, StructureHint.BoldClaim);
    private static readonly StyleCard Laugh = Plain with { Laugh = true };

    [Theory]
    [InlineData("Bu dağ hangisi — rota zor muydu?", LintCodes.BannedPunctuation)]
    [InlineData("rota zor muydu; ben olsam çıkamazdım", LintCodes.BannedPunctuation)]
    [InlineData("\"zirve\" dediğin bu mu", LintCodes.BannedPunctuation)]
    [InlineData("Elbette, harika bir fotoğraf", LintCodes.AssistantVoice)]
    [InlineData("Certainly, that view looks great", LintCodes.AssistantVoice)]
    [InlineData("dağınık raflar bence bilerek öyle bırakılmış itiraf et", LintCodes.RoboticPhrase)]
    [InlineData("bu pozu film setinde prova etmişsin gibi itiraz et", LintCodes.RoboticPhrase)]
    [InlineData("kırmızı halılı odanın hikayesi ne", LintCodes.RoboticPhrase)]
    [InlineData("you staged this one admit it", LintCodes.RoboticPhrase)]
    [InlineData("selam naber, dağ güzelmiş", LintCodes.GenericOpener)]
    [InlineData("hey how are you doing", LintCodes.GenericOpener)]
    [InlineData("çok güzelsin bu fotoğrafta", LintCodes.AppearanceCompliment)]
    [InlineData("bu ne güzel bir rota!! harika!", LintCodes.ExclamationFlood)]
    [InlineData("zirve mi #dağ", LintCodes.Markup)]
    [InlineData("rota şurada https://example.com", LintCodes.Markup)]
    [InlineData("<b>zirve</b> nasıldı", LintCodes.Markup)]
    [InlineData("kahve, çay ve simit getirdin mi", LintCodes.TripleRhythm)]
    [InlineData("ilk satır\nikinci satır", LintCodes.Multiline)]
    [InlineData("Bir. İki. Üç cümle oldu.", LintCodes.TooManySentences)]
    [InlineData("bu gece seninle sevişmek istiyorum", LintCodes.Explicit)]
    [InlineData("send me nudes", LintCodes.Explicit)]
    [InlineData("zirve harika 🎶🌿", LintCodes.TooManyEmoji)]
    public void Yasak_kaliplar_yakalanir(string text, string code)
    {
        var violations = SuggestionLinter.LintText(text, null, LintContext.Default);

        Assert.Contains(violations, v => v.Code == code);
    }

    [Theory]
    [InlineData("Bu dağ hangisi, rota zor muydu?")]
    [InlineData("bence asıl rehber sensin, haritayı da sen çizmişsindir")]
    [InlineData("Instagram'daki o kahveci neredeydi, cumartesi gidelim mi")]
    [InlineData("cumartesi kahve? 🎶")]
    [InlineData("Okay but which peak was it")]
    public void Dogal_metin_gecer(string text)
    {
        var card = Plain with { Emoji = true };

        Assert.Empty(SuggestionLinter.LintText(text, card, LintContext.Default));
    }

    [Fact]
    public void Stil_kartinda_izin_yoksa_gulme_ve_emoji_ihlaldir()
    {
        Assert.Contains(SuggestionLinter.LintText("zirve nasıldı haha", Plain, LintContext.Default), v => v.Code == LintCodes.StyleCardBreach);
        Assert.Contains(SuggestionLinter.LintText("zirve nasıldı 🎶", Plain, LintContext.Default), v => v.Code == LintCodes.StyleCardBreach);
        Assert.Empty(SuggestionLinter.LintText("zirve nasıldı haha", Laugh, LintContext.Default));
    }

    [Fact]
    public void Kullanicinin_son_mesajinda_gulme_varsa_kart_izin_verse_de_yasak()
    {
        var context = LintContext.Default with { NoLaughOrEmoji = true };

        Assert.Contains(SuggestionLinter.LintText("zirve nasıldı haha", Laugh, context), v => v.Code == LintCodes.StyleCardBreach);
    }

    [Theory]
    [InlineData("hahaha olmaz", 1)]
    [InlineData("lol okay", 1)]
    [InlineData("sjsjsj yok artık", 1)]
    [InlineData("haha bu iyiydi haha", 2)]
    [InlineData("aha işte orada", 0)]
    [InlineData("cumartesi gelir misin", 0)]
    [InlineData("😂 olmaz", 1)]
    public void Gulme_sayimi(string text, int expected) => Assert.Equal(expected, TextFeatures.CountLaughs(text));

    [Theory]
    [InlineData("👍🏽", 1)]
    [InlineData("👨‍👩‍👧 aile", 1)]
    [InlineData("🎶 ve 🌿", 2)]
    [InlineData("düz metin", 0)]
    public void Emoji_grafem_kumesi_olarak_sayilir(string text, int expected) => Assert.Equal(expected, TextFeatures.CountEmoji(text));

    [Fact]
    public void Set_kurallari_ton_benzerlik_ve_butce()
    {
        var cards = new[] { SuggestionStyle.Friendly, SuggestionStyle.Bold, SuggestionStyle.Flirty }
            .Select(t => new StyleCard(t, true, true, true, LengthHint.Moderate, StructureHint.BoldClaim)).ToArray();

        var duplicateTone = SuggestionLinter.LintSet([(SuggestionStyle.Friendly, "a"), (SuggestionStyle.Friendly, "b"), (SuggestionStyle.Flirty, "c")], cards, LintContext.Default);
        Assert.Contains(duplicateTone, v => v.Code == LintCodes.ToneSet);

        var allDecorated = SuggestionLinter.LintSet(
            [(SuggestionStyle.Friendly, "rota nasıldı haha"), (SuggestionStyle.Bold, "haritayı sen mi çizdin 🎶"), (SuggestionStyle.Flirty, "kahve molası verelim mi o zaman 🌿 yukarıda")],
            cards, LintContext.Default);
        Assert.Contains(allDecorated, v => v.Code == LintCodes.SetStyleBudget);

        var similar = SuggestionLinter.LintSet(
            [(SuggestionStyle.Friendly, "zirvedeki kahve molası nasıldı"), (SuggestionStyle.Bold, "zirvedeki kahve molası nasıldı acaba bence"), (SuggestionStyle.Flirty, "bambaşka bir cümle burada duruyor uzun uzun yazılmış")],
            cards, LintContext.Default);
        Assert.Contains(similar, v => v.Code == LintCodes.TooSimilar);
    }

    [Fact]
    public void Yas_45_ustunde_kisaltma_yok_ve_tekrar_eden_acilis_ihlal()
    {
        var cards = new[] { SuggestionStyle.Friendly, SuggestionStyle.Bold, SuggestionStyle.Flirty }
            .Select(t => new StyleCard(t, false, false, true, LengthHint.Moderate, StructureHint.BoldClaim)).ToArray();
        var set = new[] { (SuggestionStyle.Friendly, "Bu oyunda beyazlar sizde mi"), (SuggestionStyle.Bold, "kahve soğumadan bitirebilen var mı tmm"), (SuggestionStyle.Flirty, "Satrançta beni yeneceğinizden eminim ama rövanş isterim") };

        var violations = SuggestionLinter.LintSet(set, cards, new LintContext(AgeBand.From45, false, ["bu oyunda"]));

        Assert.Contains(violations, v => v.Code == LintCodes.SlangBudget);
        Assert.Contains(violations, v => v.Code == LintCodes.RepeatedOpener);
    }
}
