using System.Security.Cryptography;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests.AiEngine;

/// <summary>§4.3 hedef ve konuşan ayrımı, §4.9 amaç kuralı (ADR-040, ADR-041).</summary>
public sealed class ChatTargetTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    /// <summary>İkinci üretim için farklı açılışlı öneriler (linter son açılışları tekrar ettirmez).</summary>
    private static readonly object[] Fresh =
    [
        new { tone = "arkadasca", text = "çadırı kurarken en çok ne zorladı seni?" },
        new { tone = "curetkar", text = "ilk kampta çadır kurduysan bence doğuştan yeteneklisin, kanıtla" },
        new { tone = "flortoz", text = "bir dahaki kampa beni de alırsan ateşi ben yakarım, söz" },
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AnalyzeInput Input(ChatTarget target = ChatTarget.General, NormalizedPoint? point = null, ChatGoal goal = ChatGoal.Reply) =>
        new(Png, "image/png", null, ReplyLanguage.Tr, false, null, []) { Target = target, SelectedPoint = point, Goal = goal };

    [Fact]
    public async Task Genel_hedefte_siralar_ve_son_karsi_taraf_grubu_doner()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(mode: "chat")));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(), Ct);

        Assert.Equal(ReplyTarget.LastOtherTurn, result.ReplyTarget);
        Assert.Equal([Speaker.User, Speaker.Other], result.Turns.Select(t => t.Speaker));
        Assert.Equal(SpeakerConfidence.High, result.SpeakerConfidence);
        Assert.Contains("target: general", llm.Requests[0].UserText, StringComparison.Ordinal);
        Assert.Contains("consecutive messages from them count as one turn", llm.Requests[0].UserText, StringComparison.Ordinal);
        Assert.Equal(2, result.Context!.Turns.Count);
    }

    [Fact]
    public async Task Belirli_mesajda_yalnizca_dokunma_konumu_gider_yanlis_hedef_yeniden_denenir()
    {
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", replyTarget: "last_other_turn")),
            _ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", replyTarget: "selected_message")));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(ChatTarget.Selected, new NormalizedPoint(0.25, 0.6)), Ct);

        Assert.Equal(ReplyTarget.SelectedMessage, result.ReplyTarget);
        Assert.Equal(ChatTarget.Selected, result.Context!.Target);
        Assert.Contains("x=0.25, y=0.6", llm.Requests[0].UserText, StringComparison.Ordinal);
        Assert.Contains("reply_target: must be selected_message", llm.Requests[1].UserText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fotografta_hedef_ve_amac_yok_sayilir()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(turns: [new { speaker = "other", text_short = "x" }])));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(goal: ChatGoal.SteerFlirty), Ct);

        Assert.Equal(AnalysisStatus.Ok, result.Status);
        Assert.Equal(ReplyTarget.None, result.ReplyTarget);
        Assert.Empty(result.Turns);
        Assert.Equal(ChatGoal.Reply, result.Goal);
        Assert.Equal(GoalStatus.None, result.GoalStatus);
    }

    [Fact]
    public async Task Siralar_son_sekize_ve_seksen_karaktere_kisaltilir()
    {
        var turns = Enumerable.Range(0, 11).Select(i => (object)new { speaker = i % 2 == 0 ? "other" : "user", text_short = new string('a', 120) + i }).ToArray();
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", turns: turns)));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(), Ct);

        Assert.Equal(SuggestionEngine.MaxTurns, result.Turns.Count);
        Assert.All(result.Turns, t => Assert.True(t.TextShort.Length <= SuggestionEngine.MaxTurnLength));
    }

    [Fact]
    public async Task Amac_uygulanir_ve_baglamda_korunur()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", signal: "engaged", goalApplied: true)));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(goal: ChatGoal.SteerFlirty), Ct);

        Assert.Equal(GoalStatus.Applied, result.GoalStatus);
        Assert.Equal(ChatGoal.SteerFlirty, result.Context!.Goal);
        Assert.Contains("steer_flirty", llm.Requests[0].UserText, StringComparison.Ordinal);
        Assert.Contains("One step only", llm.Requests[0].UserText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("uncomfortable", ChatGoal.SteerFlirty)]
    [InlineData("uncomfortable", ChatGoal.Revive)]
    [InlineData("disinterested", ChatGoal.SteerBold)]
    public async Task Sinyal_izin_vermiyorsa_model_uygulasa_bile_amac_reddedilir(string signal, ChatGoal goal)
    {
        object[] repair =
        [
            new { tone = "mesafeli", text = "haklısın, fazla kaçtı kusura bakma" },
            new { tone = "arkadasca", text = "tamam geri adım atıyorum, kitap önerin hâlâ geçerli mi" },
        ];
        var suggestions = signal == "uncomfortable" ? repair : null;
        var exit = signal == "disinterested" ? "tamam, iyi akşamlar dilerim" : "";
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(EngineTests.Output(suggestions, mode: "chat", signal: signal, exitAdvice: exit, goalApplied: true)),
            _ => ScriptedLlm.Json(EngineTests.Output(suggestions, mode: "chat", signal: signal, exitAdvice: exit, goalApplied: false)));

        var result = await EngineTests.Engine(llm).AnalyzeAsync(Input(goal: goal), Ct);

        Assert.Equal(GoalStatus.Blocked, result.GoalStatus);
        Assert.Equal(2, llm.Requests.Count);
        Assert.Contains("goal_applied: the goal", llm.Requests[1].UserText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChatGoal.Reply, OtherPartySignal.Boundary, true)]
    [InlineData(ChatGoal.SteerFlirty, OtherPartySignal.Engaged, true)]
    [InlineData(ChatGoal.SteerFlirty, OtherPartySignal.Unknown, true)]
    [InlineData(ChatGoal.SteerFlirty, OtherPartySignal.Disinterested, false)]
    [InlineData(ChatGoal.SteerBold, OtherPartySignal.Uncomfortable, false)]
    [InlineData(ChatGoal.SteerBold, OtherPartySignal.Boundary, false)]
    [InlineData(ChatGoal.Revive, OtherPartySignal.Disinterested, true)]
    [InlineData(ChatGoal.Revive, OtherPartySignal.Uncomfortable, false)]
    [InlineData(ChatGoal.Revive, OtherPartySignal.Boundary, false)]
    public void Amac_kurali(ChatGoal goal, OtherPartySignal signal, bool allowed) =>
        Assert.Equal(allowed, GoalPolicy.IsAllowed(goal, signal));

    [Fact]
    public async Task Konusan_duzeltmesi_ekransiz_yeniden_uretir_ve_kullanicinin_cevabini_esas_alir()
    {
        var turns = new object[] { new { speaker = "other", text_short = "kamp yaptım" }, new { speaker = "unknown", text_short = "sen yaptın mı" } };
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", turns: turns, confidence: "low")),
            _ => ScriptedLlm.Json(EngineTests.Output(Fresh, mode: "chat", turns: turns, confidence: "low")));
        var engine = EngineTests.Engine(llm);
        var first = await engine.AnalyzeAsync(Input(goal: ChatGoal.Revive), Ct);
        Assert.Equal(SpeakerConfidence.Low, first.SpeakerConfidence);

        var corrected = await engine.CorrectSpeakerAsync(first.Context!, Speaker.Other, Ct);

        Assert.Equal(AnalysisStatus.Ok, corrected.Status);
        Assert.Null(llm.Requests[1].Image);
        Assert.Contains("corrected who sent the last message", llm.Requests[1].UserText, StringComparison.Ordinal);
        Assert.Contains("other: sen yaptın mı", llm.Requests[1].UserText, StringComparison.Ordinal);
        Assert.Contains("goal: revive", llm.Requests[1].UserText, StringComparison.Ordinal);
        Assert.Equal(Speaker.Other, corrected.Turns[^1].Speaker);
        Assert.Equal(SpeakerConfidence.High, corrected.SpeakerConfidence);
        Assert.Equal(ChatGoal.Revive, corrected.Context!.Goal);
    }

    [Fact]
    public async Task Konusan_duzeltmesi_fotograf_baglaminda_reddedilir()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output()));
        var engine = EngineTests.Engine(llm);
        var photo = (await engine.AnalyzeAsync(Input(), Ct)).Context!;

        Assert.False(SuggestionEngine.CanCorrectSpeaker(photo));
        await Assert.ThrowsAsync<ArgumentException>(() => engine.CorrectSpeakerAsync(photo, Speaker.User, Ct));
    }

    [Fact]
    public async Task Elle_girilen_yas_duzeltmede_korunur()
    {
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", age: "18-24")),
            _ => ScriptedLlm.Json(EngineTests.Output(Fresh, mode: "chat", age: "18-24")));
        var engine = EngineTests.Engine(llm);
        var first = await engine.AnalyzeAsync(Input() with { ManualAge = 40 }, Ct);

        var corrected = await engine.CorrectSpeakerAsync(first.Context!, Speaker.User, Ct);

        Assert.Equal(AgeBand.From35To44, corrected.AgeBand);
        Assert.Equal(AgeSource.User, corrected.AgeSource);
    }

    [Fact]
    public async Task Context_token_siralari_hedefi_ve_amaci_tasir()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(EngineTests.Output(mode: "chat", signal: "engaged", goalApplied: true, replyTarget: "selected_message", confidence: "low")));
        var context = (await EngineTests.Engine(llm).AnalyzeAsync(Input(ChatTarget.Selected, new NormalizedPoint(0.5, 0.5), ChatGoal.SteerBold), Ct)).Context!;
        var options = new ContextTokenOptions { ActiveKid = "k1" };
        options.Keys.Add(new ContextTokenKeyOptions { Kid = "k1", Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) });
        var service = new ContextTokenService(Options.Create(options), new MutableTime(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero)));
        var (user, device) = (Guid.NewGuid(), Guid.NewGuid());

        var (status, opened) = service.Open(service.Seal(context, user, device), user, device);

        Assert.Equal(ContextTokenStatus.Valid, status);
        Assert.Equal(context.Turns, opened!.Turns);
        Assert.Equal(SpeakerConfidence.Low, opened.SpeakerConfidence);
        Assert.Equal(ChatTarget.Selected, opened.Target);
        Assert.Equal(ChatGoal.SteerBold, opened.Goal);
        Assert.Equal(GoalStatus.Applied, opened.GoalStatus);
    }
}
