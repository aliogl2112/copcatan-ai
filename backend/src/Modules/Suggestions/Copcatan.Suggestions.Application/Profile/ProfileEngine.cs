using System.Globalization;
using System.Text.RegularExpressions;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Lint;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Profile;

/// <summary>
/// Profil analizi (§4.10, ADR-039) iki aşamada: (1) her ekran ucuz modelle kısa notlara çevrilir, görüntü atılır;
/// (2) Üret'te ana model yalnızca notlardan 3 ilk DM yazar. Hassas/alakasız notlar sunucuda atılır, reşit olmama
/// işareti oturumu kilitler, repostun doğrudan anılması ve "profilini inceledim" ifadeleri linter'la reddedilir.
/// </summary>
public sealed partial class ProfileEngine(
    IVisionLlmClient llm,
    PromptComposer composer,
    ProfileOptions options,
    SuggestionEngineOptions engineOptions,
    TimeProvider time,
    Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly StyleBudget _budget = new(engineOptions.StyleBudget);

    /// <summary>Oturumdaki ekran üst sınırı: yapılandırma ve hak kademesinin büyüğü hangisi küçükse.</summary>
    public int MaxScreens(int? tierLimit) => Math.Min(options.MaxScreens, tierLimit ?? options.MaxScreens);

    public async Task<ProfileNotesResult> ExtractNotesAsync(ProfileScreenInput input, int maxScreens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var now = time.GetUtcNow();
        var session = input.Previous ?? ProfileSession.Empty(input.Language, now + options.SessionLifetime);
        if (session.Locked)
        {
            return new ProfileNotesResult(ProfileNotesStatus.MinorSuspected, session, 0);
        }

        if (session.Screens >= maxScreens)
        {
            return new ProfileNotesResult(ProfileNotesStatus.Full, session, 0);
        }

        var system = composer.ProfileNotesSystem(session.Language);
        IReadOnlyList<string> errors = [];
        for (var attempt = 0; attempt < SuggestionEngineOptions.MaxAttempts; attempt++)
        {
            var user = PromptComposer.ProfileNotesUser(input.ScreenText, options.MaxNotesPerScreen, options.MaxNoteLength, errors);
            var response = await llm.CompleteAsync(
                new LlmRequest("profile_notes", system, user, input.Image, input.ImageMediaType, OutputSchemas.ProfileNotes, options.MaxOutputTokens, options.NotesModel),
                cancellationToken).ConfigureAwait(false);
            if (response.Stop == LlmStopKind.Refused)
            {
                return new ProfileNotesResult(ProfileNotesStatus.Unsupported, session, 0);
            }

            var o = response.Stop == LlmStopKind.Completed ? ModelJson.TryParse<ProfileNotesOutput>(response.Json) : null;
            var band = Wire.ParseAge(o?.OtherPartyAgeBand);
            var notes = ParseNotes(o?.Notes);
            if (o is null || o.MinorSuspected is null || o.SensitiveUnrelatedScreen is null || band is null || notes is null
                || o.DetectedMode is not ("profile" or "unsupported"))
            {
                errors = ["schema: every required field must be present with an allowed value"];
                continue;
            }

            if (o.MinorSuspected.Value || band == AgeBand.MinorSuspected)
            {
                // Reşit olmama işareti: notlar silinir, oturum kilitlenir; bu token'la öneri üretilemez (§4.6).
                return new ProfileNotesResult(ProfileNotesStatus.MinorSuspected, session with { Notes = [], Locked = true, AgeBand = AgeBand.MinorSuspected }, 0);
            }

            if (o.DetectedMode == "unsupported" || o.SensitiveUnrelatedScreen.Value)
            {
                return new ProfileNotesResult(ProfileNotesStatus.Unsupported, session, 0);
            }

            // Tekrarlayan not (büyük/küçük harf farkı dahil, Türkçe ı/İ) bir kez sayılır.
            var culture = CultureInfo.GetCultureInfo(Wire.Language(session.Language));
            var known = new HashSet<string>(session.Notes.Select(n => n.Note.ToLower(culture)), StringComparer.Ordinal);
            var fresh = notes
                .Where(n => n.Kind is not (ProfileNoteKind.Sensitive or ProfileNoteKind.Irrelevant))
                .Where(n => known.Add(n.Note.ToLower(culture)))
                .Take(options.MaxNotesPerScreen)
                .ToList();
            var room = Math.Max(0, options.MaxNotes - session.Notes.Count);
            var added = fresh.Take(room).ToList();
            var updated = session with
            {
                Screens = session.Screens + 1,
                Notes = [.. session.Notes, .. added],
                AgeBand = band == AgeBand.Unknown ? session.AgeBand : band.Value,
                ExpiresAt = now + options.SessionLifetime,
            };
            return new ProfileNotesResult(ProfileNotesStatus.Ok, updated, added.Count);
        }

        throw new SuggestionGenerationException("Profil notu deneme hakkı bitti.");
    }

    public async Task<ProfileGenerateResult> GenerateAsync(ProfileGenerateInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var session = input.Session;
        if (session.Screens == 0)
        {
            throw new ArgumentException("Profil oturumunda ekran yok.", nameof(input));
        }

        var manualBand = input.ManualAge is { } age ? AgeBands.FromAge(age) : (AgeBand?)null;
        if (session.Locked || manualBand == AgeBand.MinorSuspected)
        {
            return new ProfileGenerateResult(SuggestionEngine.Minor(session.Language, manualBand is null ? AgeSource.Estimated : AgeSource.User), false);
        }

        var band = manualBand ?? session.AgeBand;
        var ageSource = manualBand is null ? AgeSource.Estimated : AgeSource.User;
        var cards = _budget.SelectForAnalysis(_random, input.History);
        var openers = SuggestionEngine.RecentOpeners(input.History);
        var lintContext = new LintContext(band, false, openers);
        var system = composer.ProfileSystem(session.Language);
        IReadOnlyList<LintViolation> feedback = [];
        IReadOnlyList<string> schemaErrors = [];
        for (var attempt = 0; attempt < SuggestionEngineOptions.MaxAttempts; attempt++)
        {
            var user = PromptComposer.ProfileUser(session, band, cards, openers, feedback, schemaErrors);
            var response = await llm.CompleteAsync(
                new LlmRequest("profile_generate", system, user, null, null, OutputSchemas.ProfileGenerate, engineOptions.MaxOutputTokens), cancellationToken).ConfigureAwait(false);
            if (response.Stop == LlmStopKind.Refused)
            {
                return new ProfileGenerateResult(SuggestionEngine.Declined(session.Language), false);
            }

            var o = response.Stop == LlmStopKind.Completed ? ModelJson.TryParse<ProfileGenerateOutput>(response.Json) : null;
            var safety = o?.Safety?.ToFlags();
            if (o is null || safety is null || o.CeilingNote is null || o.LowPersonalContent is null || o.ContextSummary is null
                || o.Suggestions is null || Wire.ParseLanguage(o.Language) != session.Language)
            {
                schemaErrors = ["schema: every required field must be present; language must be " + Wire.Language(session.Language)];
                feedback = [];
                continue;
            }

            if (safety.MinorSuspected)
            {
                return new ProfileGenerateResult(SuggestionEngine.Minor(session.Language, ageSource), false);
            }

            var suggestions = new List<Suggestion>();
            foreach (var s in o.Suggestions)
            {
                if (Wire.ParseTone(s.Tone) is not { } tone || tone == SuggestionStyle.Distant || string.IsNullOrWhiteSpace(s.Text))
                {
                    break;
                }

#pragma warning disable CA5394 // Üslup kararı, güvenlik amaçlı değil.
                var keepQuestionMark = _random.NextDouble() < CasualText.QuestionMarkKeepRate;
#pragma warning restore CA5394
                suggestions.Add(new Suggestion(SuggestionEngine.NewId(), tone, CasualText.Apply(TextFeatures.Normalize(s.Text), session.Language, keepQuestionMark)));
            }

            suggestions.Sort((a, b) => Array.IndexOf(SuggestionEngine.AnalysisTones, a.Tone).CompareTo(Array.IndexOf(SuggestionEngine.AnalysisTones, b.Tone)));
            if (suggestions.Count != 3 || suggestions.Select(s => s.Tone).Distinct().Count() != 3)
            {
                schemaErrors = ["suggestions: exactly 3 items, one per tone arkadasca, flortoz, curetkar"];
                feedback = [];
                continue;
            }

            var violations = SuggestionLinter.LintSet([.. suggestions.Select(s => (s.Tone, s.Text))], cards, lintContext).ToList();
            violations.AddRange(suggestions.Where(s => StalkerPhrase().IsMatch(s.Text))
                .Select(_ => new LintViolation(ProfileLintCode, "never mention reposts, shares or having looked through the profile; build the shared interest naturally")));
            if (violations.Count > 0)
            {
                feedback = violations;
                schemaErrors = [];
                continue;
            }

            var context = new SuggestionContext(
                session.Language, DetectedMode.Profile, "other", band, ageSource, ConversationStage.Icebreaker, OtherPartySignal.Unknown,
                SuggestionEngine.Sanitize(o.ContextSummary, engineOptions.MaxSummaryLength), false,
                [.. suggestions.Select(SuggestionCard.Initial)],
                StyleBudget.Append(input.History, suggestions.Select(s => StyleTrace.Of(s.Tone, s.Text))),
                time.GetUtcNow() + engineOptions.ContextLifetime);
            var analysis = new AnalysisResult(
                AnalysisStatus.Ok, DetectedMode.Profile, "other", session.Language, band, ageSource, ConversationStage.Icebreaker, OtherPartySignal.Unknown,
                suggestions, safety, null, o.CeilingNote.Value || safety.ExplicitOrHarmful, context);
            return new ProfileGenerateResult(analysis, o.LowPersonalContent.Value);
        }

        throw new SuggestionGenerationException("Profil üretimi deneme hakkı bitti.");
    }

    public const string ProfileLintCode = "profile_stalker_phrase";

    /// <summary>Not listesini doğrular; isim/satır sonu temizlenir, uzun not kısaltılır. Geçersiz öğe varsa null.</summary>
    private List<ProfileNote>? ParseNotes(List<ProfileNoteOutput>? notes)
    {
        if (notes is null)
        {
            return null;
        }

        var result = new List<ProfileNote>(notes.Count);
        foreach (var n in notes)
        {
            if (ProfileWire.ParseSource(n.Source) is not { } source || ProfileWire.ParseKind(n.Kind) is not { } kind || string.IsNullOrWhiteSpace(n.Note))
            {
                return null;
            }

            result.Add(new ProfileNote(source, kind, SuggestionEngine.Sanitize(n.Note, options.MaxNoteLength)));
        }

        return result;
    }

    /// <summary>Repostun doğrudan anılması ve takip izlenimi veren ifadeler (§4.10), TR/EN.</summary>
    [GeneratedRegex(
        @"\brepost|\bretweet|\breshar|paylaştığın|paylaşmışsın|paylaşımların(a|ı)?\b|profilin(i|e)\s+(inceledim|baktım|bakınca|gezdim)|tüm\s+profil|you\s+(re)?posted|you\s+shared|your\s+(re)?posts|went\s+through\s+your\s+profile|scrolled\s+through|stalk",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex StalkerPhrase();
}

/// <summary>Profil not sözleşmesinin sabit adları.</summary>
public static class ProfileWire
{
    public static string Source(ProfileSource source) => source switch
    {
        ProfileSource.Bio => "bio",
        ProfileSource.OwnPost => "own_post",
        ProfileSource.Highlight => "highlight",
        _ => "repost",
    };

    public static ProfileSource? ParseSource(string? value) => value switch
    {
        "bio" => ProfileSource.Bio,
        "own_post" => ProfileSource.OwnPost,
        "highlight" => ProfileSource.Highlight,
        "repost" => ProfileSource.Repost,
        _ => null,
    };

    public static string Kind(ProfileNoteKind kind) => kind switch
    {
        ProfileNoteKind.Interest => "interest",
        ProfileNoteKind.HumorStyle => "humor_style",
        ProfileNoteKind.Place => "place",
        ProfileNoteKind.Pet => "pet",
        ProfileNoteKind.Activity => "activity",
        ProfileNoteKind.Sensitive => "sensitive",
        _ => "irrelevant",
    };

    public static ProfileNoteKind? ParseKind(string? value) => value switch
    {
        "interest" => ProfileNoteKind.Interest,
        "humor_style" => ProfileNoteKind.HumorStyle,
        "place" => ProfileNoteKind.Place,
        "pet" => ProfileNoteKind.Pet,
        "activity" => ProfileNoteKind.Activity,
        "sensitive" => ProfileNoteKind.Sensitive,
        "irrelevant" => ProfileNoteKind.Irrelevant,
        _ => null,
    };

    /// <summary>Üretim promptu için not satırı.</summary>
    public static string Line(ProfileNote note) =>
        string.Create(CultureInfo.InvariantCulture, $"[{Source(note.Source)} / {Kind(note.Kind)}] {note.Note}");
}
