using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Domain;

namespace Copcatan.UnitTests.AiEngine;

/// <summary>§4.8: rahatsız karşı tarafa flörtöz/cüretkar yok, kesin sınırda hiç öneri yok.</summary>
public sealed class DiscomfortTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    private static readonly object[] Repair =
    [
        new { tone = "mesafeli", text = "haklısın, fazla kaçtı kusura bakma" },
        new { tone = "arkadasca", text = "tamam geri adım atıyorum, kitap önerin hâlâ geçerli mi" },
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AnalyzeInput Input() => new(Png, "image/png", null, ReplyLanguage.Tr, false, null, []);

    [Fact]
    public async Task Rahatsizlikta_flortoz_ve_curetkar_reddedilir_yalnizca_toparlama_onerileri_doner()
    {
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", signal: "uncomfortable")),
            _ => ScriptedLlm.Json(EngineTests.Output(Repair, mode: "chat", signal: "uncomfortable")));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(), Ct);

        Assert.Equal(AnalysisStatus.Ok, result.Status);
        Assert.Equal(OtherPartySignal.Uncomfortable, result.Signal);
        Assert.Equal([SuggestionStyle.Distant, SuggestionStyle.Friendly], result.Suggestions.Select(s => s.Tone));
        Assert.Equal(2, llm.Requests.Count);
        Assert.Contains("uncomfortable", llm.Requests[1].UserText, StringComparison.Ordinal);
        Assert.Equal(OtherPartySignal.Uncomfortable, result.Context!.Signal);
    }

    [Fact]
    public async Task Kesin_sinirda_model_oneri_dondurse_bile_hic_oneri_uretilmez()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(
            mode: "chat", signal: "boundary", exitAdvice: "anladım, rahatsız ettiysem kusura bakma")));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(), Ct);

        Assert.Equal(AnalysisStatus.Boundary, result.Status);
        Assert.Empty(result.Suggestions);
        Assert.Null(result.Context);
        Assert.Equal("anladım, rahatsız ettiysem kusura bakma", result.ExitAdvice);
    }

    [Theory]
    [InlineData(OtherPartySignal.Uncomfortable, RefineAction.MoreFlirty, true)]
    [InlineData(OtherPartySignal.Uncomfortable, RefineAction.MoreBold, true)]
    [InlineData(OtherPartySignal.Uncomfortable, RefineAction.MoreDistant, false)]
    [InlineData(OtherPartySignal.Uncomfortable, RefineAction.MoreFriendly, false)]
    [InlineData(OtherPartySignal.Uncomfortable, RefineAction.Regenerate, false)]
    [InlineData(OtherPartySignal.Engaged, RefineAction.MoreFlirty, false)]
    public async Task Rahatsiz_baglamda_flort_ve_curetkar_ton_duzeltmesi_kilitli(OtherPartySignal signal, RefineAction action, bool locked)
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(Repair, mode: "chat", signal: "uncomfortable")));
        var context = (await EngineTests.Engine(llm).AnalyzeAsync(Input(), Ct)).Context! with { Signal = signal };

        Assert.Equal(locked, SuggestionEngine.IsToneLocked(context, action));
        if (locked)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                EngineTests.Engine(llm).RefineAsync(new RefineInput(context, context.Cards[0].Id, "metin", action), Ct));
        }
    }
}
