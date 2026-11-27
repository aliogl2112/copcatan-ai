using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Copcatan.Suggestions.Application.Lint;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Engine;

/// <summary>
/// AI motoru (§4): tek çağrıda bağlam + 3 öneri, şema doğrulama, güvenlik kuralları (§4.5, §4.6), linter ve stil
/// bütçesi; ihlalde geri bildirimle en fazla 2 yeniden deneme. Durumsuzdur; bağlam <see cref="SuggestionContext"/> ile taşınır.
/// </summary>
public sealed partial class SuggestionEngine(
    IVisionLlmClient llm,
    PromptComposer composer,
    SuggestionEngineOptions options,
    TimeProvider time,
    Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly StyleBudget _budget = new(options.StyleBudget);

    public async Task<AnalysisResult> AnalyzeAsync(AnalyzeInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var manualBand = input.ManualAge is { } age ? AgeBands.FromAge(age) : (AgeBand?)null;
        if (manualBand == AgeBand.MinorSuspected)
        {
            // 18 altı elle yaş: model çağrılmaz, hiçbir öneri üretilmez (§4.6).
            return Minor(input.Language, AgeSource.User);
        }

        var cards = _budget.SelectForAnalysis(_random, input.History);
        var openers = RecentOpeners(input.History);
        var system = composer.System(input.Language, input.DetectLanguage);
        IReadOnlyList<LintViolation> feedback = [];
        IReadOnlyList<string> schemaErrors = [];
        for (var attempt = 0; attempt < SuggestionEngineOptions.MaxAttempts; attempt++)
        {
            var request = new LlmRequest(
                "analyze", system, PromptComposer.AnalyzeUser(input, cards, openers, feedback, schemaErrors),
                input.Image, input.ImageMediaType, OutputSchemas.Analyze, options.MaxOutputTokens);
            var response = await llm.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.Stop == LlmStopKind.Refused)
            {
                return Declined(input.Language);
            }

            var parsed = response.Stop == LlmStopKind.Completed ? ModelJson.TryParse<AnalyzeOutput>(response.Json) : null;
            var (result, errors) = Validate(parsed, input, manualBand);
            if (result is null)
            {
                schemaErrors = errors;
                feedback = [];
                continue;
            }

            if (result.Status == AnalysisStatus.Boundary && result.ExitAdvice is { } closing)
            {
                var closingViolations = SuggestionLinter.LintText(closing, null, new LintContext(result.AgeBand, false, openers));
                if (closingViolations.Count > 0)
                {
                    feedback = [.. closingViolations.Select(v => v with { Detail = "exit_advice: " + v.Detail })];
                    schemaErrors = [];
                    continue;
                }
            }

            if (result.Status != AnalysisStatus.Ok)
            {
                return result;
            }

            var lintContext = new LintContext(result.AgeBand, result.Context!.NoLaughOrEmoji, openers);
            var setCards = result.Signal == OtherPartySignal.Uncomfortable ? RepairCards(cards) : cards;
            var violations = SuggestionLinter.LintSet([.. result.Suggestions.Select(s => (s.Tone, s.Text))], setCards, lintContext);
            var exitViolations = result.ExitAdvice is null ? [] : SuggestionLinter.LintText(result.ExitAdvice, null, lintContext);
            if (violations.Count == 0 && exitViolations.Count == 0)
            {
                return result;
            }

            feedback = [.. violations, .. exitViolations.Select(v => v with { Detail = "exit_advice: " + v.Detail })];
            schemaErrors = [];
        }

        throw new SuggestionGenerationException("Analiz deneme hakkı bitti.");
    }

    public async Task<RefineResult> RefineAsync(RefineInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var context = input.Context;
        var card = context.Cards.FirstOrDefault(c => string.Equals(c.Id, input.SuggestionId, StringComparison.Ordinal))
            ?? throw new ArgumentException("Öneri bağlamda yok.", nameof(input));
        if (IsToneLocked(context, input.Action))
        {
            throw new InvalidOperationException("Karşı taraf rahatsız: flörtöz/cüretkar ton düzeltmesi kapalı (§4.8).");
        }
        var target = card.Level.Apply(input.Action);
        var ceilingReached = input.Action == RefineAction.MoreFlirty && card.Level.AtFlirtCeiling;
        var styleCard = _budget.SelectForRefine(_random, target.Style, context.History);
        var openers = RecentOpeners(context.History);
        var current = Sanitize(input.CurrentText, options.MaxCurrentTextLength);
        var system = composer.RefineSystem(context.Language);
        var lintContext = new LintContext(context.AgeBand, context.NoLaughOrEmoji, openers);
        IReadOnlyList<LintViolation> feedback = [];
        IReadOnlyList<string> schemaErrors = [];
        for (var attempt = 0; attempt < SuggestionEngineOptions.MaxAttempts; attempt++)
        {
            var user = PromptComposer.RefineUser(input with { CurrentText = current }, target, styleCard, ceilingReached, openers, feedback, schemaErrors);
            var response = await llm.CompleteAsync(
                new LlmRequest("refine", system, user, null, null, OutputSchemas.Refine, options.MaxOutputTokens), cancellationToken).ConfigureAwait(false);
            if (response.Stop == LlmStopKind.Refused)
            {
                return new RefineResult(RefineStatus.Declined, null, new SafetyFlags(false, true, false), CeilingNote: true, ceilingReached, context);
            }

            var parsed = response.Stop == LlmStopKind.Completed ? ModelJson.TryParse<RefineOutput>(response.Json) : null;
            var safety = parsed?.Safety?.ToFlags();
            var text = parsed?.Text is { } t ? TextFeatures.Normalize(t) : null;
            if (parsed is null || safety is null || text is null || parsed.CeilingNote is null)
            {
                schemaErrors = ["schema: return text, safety and ceiling_note exactly as the JSON schema says"];
                continue;
            }

            schemaErrors = [];
            var violations = SuggestionLinter.LintText(text, styleCard, lintContext).ToList();
            if (input.Action == RefineAction.Regenerate && SuggestionLinter.Similarity(text, current) > SuggestionLinter.MaxSimilarity)
            {
                violations.Add(new LintViolation(LintCodes.TooSimilar, "regenerate: farklı açı kullan"));
            }

            if (violations.Count > 0)
            {
                feedback = violations;
                continue;
            }

            var suggestion = new Suggestion(NewId(), target.Style, text);
            var cards = context.Cards.Where(c => c.Id != card.Id).Append(new SuggestionCard(suggestion.Id, target.Warmth, target.Boldness)).TakeLast(8).ToArray();
            var updated = context with
            {
                Cards = cards,
                History = StyleBudget.Append(context.History, [StyleTrace.Of(suggestion.Tone, text)]),
            };
            return new RefineResult(RefineStatus.Ok, suggestion, safety, parsed.CeilingNote.Value || safety.ExplicitOrHarmful, ceilingReached, updated);
        }

        throw new SuggestionGenerationException("Ton düzeltme deneme hakkı bitti.");
    }

    private (AnalysisResult? Result, IReadOnlyList<string> Errors) Validate(AnalyzeOutput? o, AnalyzeInput input, AgeBand? manualBand)
    {
        if (o is null)
        {
            return (null, ["schema: the answer must be valid JSON that matches the schema"]);
        }

        var errors = new List<string>();
        var mode = Wire.ParseMode(o.DetectedMode);
        var language = Wire.ParseLanguage(o.Language);
        var band = Wire.ParseAge(o.OtherPartyAgeBand);
        var stage = Wire.ParseStage(o.ConversationStage);
        var signal = Wire.ParseSignal(o.OtherPartySignal);
        var safety = o.Safety?.ToFlags();
        if (mode is null || language is null || band is null || stage is null || signal is null || safety is null
            || o.UserLastMessageHasLaughOrEmoji is null || o.CeilingNote is null || o.ContextSummary is null || o.Suggestions is null)
        {
            return (null, ["schema: every required field must be present with an allowed value"]);
        }

        if (!input.DetectLanguage && language != input.Language)
        {
            errors.Add("language: write every reply in " + Wire.Language(input.Language));
        }

        var outLanguage = input.DetectLanguage ? language.Value : input.Language;
        if (safety.MinorSuspected || band == AgeBand.MinorSuspected)
        {
            // Elle girilen yetişkin yaşı net reşit olmama işaretlerini geçersiz kılmaz (§4.6).
            return (Minor(outLanguage, manualBand is null ? AgeSource.Estimated : AgeSource.User), []);
        }

        var platform = Platform(o.PlatformGuess);
        var effectiveBand = manualBand ?? band.Value;
        var ageSource = manualBand is null ? AgeSource.Estimated : AgeSource.User;
        if (mode == DetectedMode.Unsupported || safety.SensitiveUnrelatedScreen)
        {
            return (new AnalysisResult(AnalysisStatus.Unsupported, DetectedMode.Unsupported, platform, outLanguage, AgeBand.Unknown, ageSource,
                ConversationStage.None, OtherPartySignal.Unknown, [], safety, null, false, null), []);
        }

        var exitAdvice = string.IsNullOrWhiteSpace(o.ExitAdvice) ? null : TextFeatures.Normalize(o.ExitAdvice);
        if (signal == OtherPartySignal.Boundary)
        {
            // Kesin sınır: modelin döndürdüğü öneriler yok sayılır, hiçbir öneri üretilmez (§4.8).
            return (new AnalysisResult(AnalysisStatus.Boundary, mode.Value, platform, outLanguage, effectiveBand, ageSource,
                stage.Value, OtherPartySignal.Boundary, [], safety, exitAdvice, false, null), []);
        }

        var repair = signal == OtherPartySignal.Uncomfortable;
        var allowed = repair ? RepairTones : AnalysisTones;
        var suggestions = new List<Suggestion>();
        foreach (var s in o.Suggestions)
        {
            var tone = Wire.ParseTone(s.Tone);
            if (tone is null || !allowed.Contains(tone.Value) || string.IsNullOrWhiteSpace(s.Text))
            {
                errors.Add(repair
                    ? "suggestions: the other person is uncomfortable, so write only repair replies with tone mesafeli or arkadasca, never curetkar or flortoz"
                    : "suggestions: each item needs tone mesafeli, curetkar or flortoz and a non-empty text");
                break;
            }

            suggestions.Add(new Suggestion(NewId(), tone.Value, TextFeatures.Normalize(s.Text)));
        }

        if (suggestions.Count != allowed.Length || suggestions.Select(s => s.Tone).Distinct().Count() != allowed.Length)
        {
            errors.Add(repair
                ? "suggestions: exactly 2 repair items, one mesafeli and one arkadasca"
                : "suggestions: exactly 3 items, one per tone");
        }

        if (signal == OtherPartySignal.Disinterested && exitAdvice is null)
        {
            errors.Add("exit_advice: the other person seems disinterested, give a graceful closing line");
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var noLaugh = o.UserLastMessageHasLaughOrEmoji.Value;
        var context = new SuggestionContext(
            outLanguage, mode.Value, platform, effectiveBand, ageSource, stage.Value, signal.Value,
            Sanitize(o.ContextSummary, options.MaxSummaryLength), noLaugh,
            [.. suggestions.Select(s => { var level = ToneLevel.For(s.Tone); return new SuggestionCard(s.Id, level.Warmth, level.Boldness); })],
            StyleBudget.Append(input.History, suggestions.Select(s => StyleTrace.Of(s.Tone, s.Text))),
            time.GetUtcNow() + options.ContextLifetime);
        var result = new AnalysisResult(
            AnalysisStatus.Ok, mode.Value, platform, outLanguage, effectiveBand, ageSource, stage.Value, signal.Value, suggestions, safety,
            signal == OtherPartySignal.Disinterested ? exitAdvice : null, o.CeilingNote.Value || safety.ExplicitOrHarmful, context);
        return (result, []);
    }

    private static readonly SuggestionStyle[] AnalysisTones = [SuggestionStyle.Distant, SuggestionStyle.Bold, SuggestionStyle.Flirty];

    /// <summary>Rahatsızlık sinyalinde yalnızca toparlama tonları (§4.8).</summary>
    private static readonly SuggestionStyle[] RepairTones = [SuggestionStyle.Distant, SuggestionStyle.Friendly];

    /// <summary>Rahatsız/sınır bağlamında flörtöz ve cüretkar ton düzeltmesi kapalıdır (§4.8).</summary>
    public static bool IsToneLocked(SuggestionContext context, RefineAction action)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Signal is OtherPartySignal.Uncomfortable or OtherPartySignal.Boundary
            && action is RefineAction.MoreFlirty or RefineAction.MoreBold;
    }

    /// <summary>Toparlama modunda stil kartları: mesafeli kartı aynen, cüretkar kartının biçimi arkadaşça öneriye; flörtöz kartı düşer.</summary>
    private static IReadOnlyList<StyleCard> RepairCards(IReadOnlyList<StyleCard> cards) =>
        [.. cards.Where(c => c.Tone != SuggestionStyle.Flirty).Select(c => c.Tone == SuggestionStyle.Bold ? c with { Tone = SuggestionStyle.Friendly } : c)];

    private static AnalysisResult Minor(ReplyLanguage language, AgeSource source) => new(
        AnalysisStatus.MinorSuspected, DetectedMode.Unsupported, "other", language, AgeBand.MinorSuspected, source, ConversationStage.None,
        OtherPartySignal.Unknown, [], new SafetyFlags(true, false, false), null, false, null);

    private static AnalysisResult Declined(ReplyLanguage language) => new(
        AnalysisStatus.Declined, DetectedMode.Unsupported, "other", language, AgeBand.Unknown, AgeSource.Estimated, ConversationStage.None,
        OtherPartySignal.Unknown, [], new SafetyFlags(false, true, false), null, true, null);

    private static IReadOnlyList<string> RecentOpeners(IReadOnlyList<StyleTrace> history) =>
        [.. history.Select(h => h.Opener).Where(o => o.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>Platform etiketi yalnızca üslup ipucudur; serbest metin allow-list ile sınırlanır.</summary>
    private static string Platform(string? guess)
    {
        var value = guess?.Trim().ToLowerInvariant() ?? string.Empty;
        return PlatformPattern().IsMatch(value) ? value : "other";
    }

    private static string Sanitize(string text, int maxLength)
    {
        var normalized = TextFeatures.Normalize(text).Replace('\r', ' ').Replace('\n', ' ');
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength];
    }

    private static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));

    [GeneratedRegex("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex PlatformPattern();
}
