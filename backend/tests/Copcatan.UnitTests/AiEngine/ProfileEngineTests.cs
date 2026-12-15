using System.Security.Cryptography;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Application.Profile;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests.AiEngine;

/// <summary>§4.10 profil analizi, ADR-039: iki aşamalı okuma, hassas notlar, reşit olmama kilidi, repost kuralları.</summary>
public sealed class ProfileEngineTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ProfileEngine Engine(IVisionLlmClient llm, ProfileOptions? options = null) => new(
        llm, new PromptComposer(TestPrompts.Library), options ?? new ProfileOptions(), new SuggestionEngineOptions(), new MutableTime(Now), new Random(7));

    private static object Notes(bool minor = false, string mode = "profile", string age = "25-34", params object[] notes) => new
    {
        detected_mode = mode,
        minor_suspected = minor,
        sensitive_unrelated_screen = false,
        other_party_age_band = age,
        notes,
    };

    private static object Note(string source, string kind, string note) => new { source, kind, note };

    private static object Generated(object[]? suggestions = null, bool low = false) => new
    {
        language = "tr",
        safety = new { minor_suspected = false, explicit_or_harmful = false, sensitive_unrelated_screen = false },
        ceiling_note = false,
        low_personal_content = low,
        context_summary = "Kaya tırmanışı yapıyor, kedisi var, Kadıköy kafeleri.",
        suggestions = suggestions ?? EngineTests.GoodSuggestions,
    };

    private static ProfileScreenInput Screen(ProfileSession? previous = null) => new(previous, Png, "image/png", null, ReplyLanguage.Tr);

    [Fact]
    public async Task Not_cikarimi_ucuz_modeli_kullanir_hassas_ve_alakasiz_notlari_atar()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(Notes(notes:
        [
            Note("own_post", "activity", "kaya tırmanışı, salonda"),
            Note("repost", "sensitive", "sensitive"),
            Note("repost", "irrelevant", "çekiliş"),
            Note("bio", "pet", "turuncu bir kedisi var " + new string('x', 200)),
            Note("own_post", "activity", "KAYA TIRMANIŞI, salonda"),
        ])));

        var result = await Engine(llm).ExtractNotesAsync(Screen(), 50, Ct);

        Assert.Equal(ProfileNotesStatus.Ok, result.Status);
        Assert.Equal(1, result.Session.Screens);
        Assert.Equal(2, result.Added);
        Assert.Equal([ProfileNoteKind.Activity, ProfileNoteKind.Pet], result.Session.Notes.Select(n => n.Kind));
        Assert.True(result.Session.Notes[1].Note.Length <= 120);
        Assert.Equal(AgeBand.From25To34, result.Session.AgeBand);
        Assert.Equal("claude-haiku-5-5", llm.Requests[0].Model);
        Assert.Equal(OutputSchemas.ProfileNotes, llm.Requests[0].OutputSchema);
        Assert.NotNull(llm.Requests[0].Image);
        Assert.Equal(Now.AddMinutes(15), result.Session.ExpiresAt);
    }

    [Fact]
    public async Task Resit_olmama_isareti_oturumu_kilitler_sonraki_ekranlar_modeli_cagirmaz()
    {
        var llm = new ScriptedLlm(
            _ => ScriptedLlm.Json(Notes(notes: [Note("bio", "interest", "basketbol")])),
            _ => ScriptedLlm.Json(Notes(minor: true, notes: [Note("bio", "interest", "lise takımı")])));
        var engine = Engine(llm);
        var first = await engine.ExtractNotesAsync(Screen(), 50, Ct);

        var locked = await engine.ExtractNotesAsync(Screen(first.Session), 50, Ct);
        var again = await engine.ExtractNotesAsync(Screen(locked.Session), 50, Ct);
        var generated = await engine.GenerateAsync(new ProfileGenerateInput(locked.Session, null, []), Ct);

        Assert.Equal(ProfileNotesStatus.MinorSuspected, locked.Status);
        Assert.True(locked.Session.Locked);
        Assert.Empty(locked.Session.Notes);
        Assert.Equal(ProfileNotesStatus.MinorSuspected, again.Status);
        Assert.Equal(AnalysisStatus.MinorSuspected, generated.Analysis.Status);
        Assert.Equal(2, llm.Requests.Count);
    }

    [Fact]
    public async Task Profil_olmayan_ekran_sayilmaz_ust_sinirda_model_cagrilmaz()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(Notes(mode: "unsupported")));
        var engine = Engine(llm);

        var unsupported = await engine.ExtractNotesAsync(Screen(), 50, Ct);
        var full = await engine.ExtractNotesAsync(Screen(unsupported.Session with { Screens = 5 }), 5, Ct);

        Assert.Equal(ProfileNotesStatus.Unsupported, unsupported.Status);
        Assert.Equal(0, unsupported.Session.Screens);
        Assert.Equal(ProfileNotesStatus.Full, full.Status);
        Assert.Single(llm.Requests);
        Assert.Equal(5, engine.MaxScreens(5));
        Assert.Equal(50, engine.MaxScreens(80));
    }

    [Fact]
    public async Task Uretim_yalnizca_notlari_okur_profil_baglami_ve_az_icerik_notu_doner()
    {
        var session = new ProfileSession(ReplyLanguage.Tr, 3, [new ProfileNote(ProfileSource.OwnPost, ProfileNoteKind.Activity, "kaya tırmanışı")],
            AgeBand.From25To34, false, Now.AddMinutes(10));
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(Generated(low: true)));

        var result = await Engine(llm).GenerateAsync(new ProfileGenerateInput(session, null, []), Ct);

        Assert.Equal(AnalysisStatus.Ok, result.Analysis.Status);
        Assert.True(result.LowPersonalContent);
        Assert.Equal(DetectedMode.Profile, result.Analysis.Mode);
        Assert.Equal(DetectedMode.Profile, result.Analysis.Context!.Mode);
        Assert.Null(llm.Requests[0].Image);
        Assert.Null(llm.Requests[0].Model);
        Assert.Contains("[own_post / activity] kaya tırmanışı", llm.Requests[0].UserText, StringComparison.Ordinal);
        Assert.Contains("repost notes are only support", llm.Requests[0].SystemPrompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tırmanış videonu repostlamışsın, ben de seviyorum")]
    [InlineData("tüm profilini inceledim, tırmanışçı olduğun belli")]
    [InlineData("paylaştığın kedi çok tatlı bu arada")]
    public async Task Repostu_dogrudan_anan_veya_takip_izlenimi_veren_oneri_reddedilir(string bad)
    {
        object[] first =
        [
            new { tone = "arkadasca", text = bad },
            new { tone = "curetkar", text = "bence asıl rehber sensin, haritayı da sen çizmişsindir kesin" },
            new { tone = "flortoz", text = "Zirvede bir kahve molası verirsek manzarayı bana sen anlatırsın diye umuyorum" },
        ];
        var session = new ProfileSession(ReplyLanguage.Tr, 2, [], AgeBand.Unknown, false, Now.AddMinutes(10));
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(Generated(first)), _ => ScriptedLlm.Json(Generated()));

        var result = await Engine(llm).GenerateAsync(new ProfileGenerateInput(session, null, []), Ct);

        Assert.Equal(AnalysisStatus.Ok, result.Analysis.Status);
        Assert.Equal(2, llm.Requests.Count);
        Assert.Contains(ProfileEngine.ProfileLintCode, llm.Requests[1].UserText, StringComparison.Ordinal);
        Assert.Contains("no usable notes", llm.Requests[0].UserText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Elle_18_alti_yas_modeli_cagirmaz_bos_oturum_reddedilir()
    {
        var llm = new ScriptedLlm(_ => ScriptedLlm.Json(Generated()));
        var session = new ProfileSession(ReplyLanguage.Tr, 1, [], AgeBand.Unknown, false, Now.AddMinutes(10));
        var engine = Engine(llm);

        var minor = await engine.GenerateAsync(new ProfileGenerateInput(session, 16, []), Ct);

        Assert.Equal(AnalysisStatus.MinorSuspected, minor.Analysis.Status);
        Assert.Empty(llm.Requests);
        await Assert.ThrowsAsync<ArgumentException>(() => engine.GenerateAsync(new ProfileGenerateInput(session with { Screens = 0 }, null, []), Ct));
    }

    [Fact]
    public void Profil_tokeni_ayni_kullanici_cihazda_acilir_baglam_tokeni_yerine_gecmez()
    {
        var options = new ContextTokenOptions { ActiveKid = "k1" };
        options.Keys.Add(new ContextTokenKeyOptions { Kid = "k1", Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) });
        var time = new MutableTime(Now);
        var service = new ContextTokenService(Options.Create(options), time);
        var (user, device) = (Guid.NewGuid(), Guid.NewGuid());
        var session = new ProfileSession(ReplyLanguage.En, 4, [new ProfileNote(ProfileSource.Highlight, ProfileNoteKind.Place, "lisbon trip")],
            AgeBand.From35To44, false, Now.AddMinutes(15));

        var token = service.SealProfile(session, user, device);
        var (status, opened) = service.OpenProfile(token, user, device);

        Assert.StartsWith("pt1.", token, StringComparison.Ordinal);
        Assert.DoesNotContain("lisbon", token, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ContextTokenStatus.Valid, status);
        Assert.Equal(session.Notes, opened!.Notes);
        Assert.Equal(4, opened.Screens);
        Assert.Equal(ContextTokenStatus.Invalid, service.OpenProfile(token, Guid.NewGuid(), device).Status);
        Assert.Equal(ContextTokenStatus.Invalid, service.Open(token, user, device).Status);
        Assert.Equal(ContextTokenStatus.Invalid, service.OpenProfile(token[..^2] + (token[^2] == 'A' ? 'B' : 'A') + token[^1], user, device).Status);
        time.Now = Now.AddMinutes(16);
        Assert.Equal(ContextTokenStatus.Expired, service.OpenProfile(token, user, device).Status);
    }

    [Fact]
    public void Prompt_paketi_profil_kurallarini_icerir()
    {
        Assert.Contains("Never interpret someone's mood", TestPrompts.Current.ProfileNotes, StringComparison.Ordinal);
        Assert.Contains("Never mention reposts", TestPrompts.Current.Profile, StringComparison.Ordinal);
    }
}
