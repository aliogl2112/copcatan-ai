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
        var manualBand = input.ManualAge is { } age
            ? AgeBands.FromAge(age)
            : input.Correction is { AgeSource: AgeSource.User } previous ? previous.AgeBand : (AgeBand?)null;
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

    /// <summary>
    /// Konuşan düzeltmesi (§4.3): kullanıcı son mesajın kimden geldiğini düzeltir; ekran yeniden gönderilmeden bağlam
    /// özeti ve düzeltilmiş sıralarla 3 öneri yeniden üretilir. Yaş, hedef ve amaç önceki bağlamdan gelir.
    /// </summary>
    public Task<AnalysisResult> CorrectSpeakerAsync(SuggestionContext context, Speaker lastSpeaker, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!CanCorrectSpeaker(context) || lastSpeaker == Speaker.Unknown)
        {
            throw new ArgumentException("Konuşan düzeltmesi yalnızca sohbet bağlamında ve kullanıcı/karşı taraf için.", nameof(lastSpeaker));
        }

        var turns = context.Turns.ToList();
        turns[^1] = turns[^1] with { Speaker = lastSpeaker };
        var input = new AnalyzeInput(null, null, null, context.Language, false, null, context.History)
        {
            Target = context.Target,
            Goal = context.Goal,
            UserGender = context.UserGender,
            OtherGender = context.OtherGender,
            Correction = context with { Turns = turns },
        };
        return AnalyzeAsync(input, cancellationToken);
    }

    public static bool CanCorrectSpeaker(SuggestionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Mode == DetectedMode.Chat && context.Turns.Count > 0;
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

        // Kartın tonu sabittir; kartta olmayan düğme reddedilir (ADR-061).
        var target = card.Level.Apply(input.Action);
        var ceilingReached = card.Level.AtLimitFor(input.Action);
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
            var text = parsed?.Text is { } t ? CasualText.Apply(TextFeatures.Normalize(t), context.Language, KeepQuestionMark()) : null;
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
            var cards = context.Cards.Where(c => c.Id != card.Id).Append(new SuggestionCard(suggestion.Id, target.Style, target.Intensity)).TakeLast(8).ToArray();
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

        var turnsOut = ParseTurns(o.Turns);
        var confidence = Wire.ParseConfidence(o.SpeakerConfidence);
        var replyTarget = Wire.ParseReplyTarget(o.ReplyTarget);
        if (turnsOut is null || confidence is null || replyTarget is null || o.GoalApplied is null)
        {
            return (null, ["schema: turns, speaker_confidence, reply_target and goal_applied must be present with allowed values"]);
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

        var chat = mode == DetectedMode.Chat;
        IReadOnlyList<ChatTurn> turns = chat ? turnsOut : [];
        if (input.Correction is not null && chat)
        {
            // Kullanıcının düzelttiği konuşan gerçektir; model yeniden yorumlayamaz (§4.3).
            turns = input.Correction.Turns;
            confidence = SpeakerConfidence.High;
        }

        var expectedTarget = !chat ? ReplyTarget.None : input.Target == ChatTarget.Selected ? ReplyTarget.SelectedMessage : ReplyTarget.LastOtherTurn;
        if (chat && replyTarget != expectedTarget)
        {
            errors.Add("reply_target: must be " + Wire.ReplyTargetName(expectedTarget) + " for this request");
        }

        if (chat && turns.Count == 0)
        {
            errors.Add("turns: list the visible chat turns with their speakers, oldest first");
        }

        var goal = chat ? input.Goal : ChatGoal.Reply;
        var goalStatus = GoalStatus.None;
        if (goal != ChatGoal.Reply)
        {
            if (!GoalPolicy.IsAllowed(goal, signal.Value))
            {
                // Sinyal yönlendirmeye izin vermiyor: model uygulamış olsa bile kabul edilmez (§4.9).
                goalStatus = GoalStatus.Blocked;
                if (o.GoalApplied.Value)
                {
                    errors.Add("goal_applied: the goal " + Wire.Goal(goal) + " is not allowed when other_party_signal is " + Wire.Signal(signal.Value)
                        + ". Ignore the goal, write normal replies and set goal_applied false");
                }
            }
            else
            {
                goalStatus = o.GoalApplied.Value ? GoalStatus.Applied : GoalStatus.None;
            }
        }

        var exitAdvice = string.IsNullOrWhiteSpace(o.ExitAdvice) ? null : CasualText.Apply(TextFeatures.Normalize(o.ExitAdvice), outLanguage);
        if (signal == OtherPartySignal.Boundary)
        {
            // Kesin sınır: modelin döndürdüğü öneriler yok sayılır, hiçbir öneri üretilmez (§4.8).
            return (new AnalysisResult(AnalysisStatus.Boundary, mode.Value, platform, outLanguage, effectiveBand, ageSource,
                stage.Value, OtherPartySignal.Boundary, [], safety, exitAdvice, false, null)
            {
                Turns = turns,
                SpeakerConfidence = confidence.Value,
                ReplyTarget = chat ? expectedTarget : ReplyTarget.None,
                Goal = goal,
                GoalStatus = goal == ChatGoal.Reply ? GoalStatus.None : GoalStatus.Blocked,
            }, []);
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
                    ? "suggestions: the other person is uncomfortable, so write only repair replies with tone arkadasca or mesafeli, never flortoz or curetkar"
                    : "suggestions: each item needs tone arkadasca, flortoz or curetkar and a non-empty text");
                break;
            }

            suggestions.Add(new Suggestion(NewId(), tone.Value, CasualText.Apply(TextFeatures.Normalize(s.Text), outLanguage, KeepQuestionMark())));
        }

        if (suggestions.Count != allowed.Length || suggestions.Select(s => s.Tone).Distinct().Count() != allowed.Length)
        {
            errors.Add(repair
                ? "suggestions: exactly 2 repair items, one arkadasca and one mesafeli"
                : "suggestions: exactly 3 items, one per tone");
        }

        // Panel kartları her zaman aynı sırada gösterir: arkadaşça, flörtöz, cüretkar (toparlamada arkadaşça, mesafeli).
        suggestions.Sort((a, b) => Array.IndexOf(allowed, a.Tone).CompareTo(Array.IndexOf(allowed, b.Tone)));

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
            [.. suggestions.Select(SuggestionCard.Initial)],
            StyleBudget.Append(input.History, suggestions.Select(s => StyleTrace.Of(s.Tone, s.Text))),
            time.GetUtcNow() + options.ContextLifetime)
        {
            Turns = turns,
            SpeakerConfidence = confidence.Value,
            Target = chat ? input.Target : ChatTarget.General,
            UserGender = input.UserGender,
            OtherGender = input.OtherGender,
            Goal = goal,
            GoalStatus = goalStatus,
        };
        var result = new AnalysisResult(
            AnalysisStatus.Ok, mode.Value, platform, outLanguage, effectiveBand, ageSource, stage.Value, signal.Value, suggestions, safety,
            signal == OtherPartySignal.Disinterested ? exitAdvice : null, o.CeilingNote.Value || safety.ExplicitOrHarmful, context)
        {
            Turns = turns,
            SpeakerConfidence = confidence.Value,
            ReplyTarget = expectedTarget,
            Goal = goal,
            GoalStatus = goalStatus,
        };
        return (result, []);
    }

    /// <summary>Mesaj başına soru işaretini koruma kararı (≈ %20, <see cref="CasualText.QuestionMarkKeepRate"/>).</summary>
#pragma warning disable CA5394 // Üslup kararı, güvenlik amaçlı değil; testte tohumlanabilir olmalı (StyleBudget ile aynı).
    internal bool KeepQuestionMark() => _random.NextDouble() < CasualText.QuestionMarkKeepRate;
#pragma warning restore CA5394

    public const int MaxTurns = 8;
    public const int MaxTurnLength = 80;

    /// <summary>Sıraları doğrular ve kısaltır: en fazla son 8, her biri ≤ 80 karakter, tek satır.</summary>
    private static List<ChatTurn>? ParseTurns(List<TurnOutput>? turns)
    {
        if (turns is null)
        {
            return null;
        }

        var result = new List<ChatTurn>(turns.Count);
        foreach (var t in turns)
        {
            if (Wire.ParseSpeaker(t.Speaker) is not { } speaker || string.IsNullOrWhiteSpace(t.TextShort))
            {
                return null;
            }

            result.Add(new ChatTurn(speaker, Sanitize(t.TextShort, MaxTurnLength)));
        }

        return result.Count <= MaxTurns ? result : result[^MaxTurns..];
    }

    /// <summary>İlk üretimin tonları ve paneldeki sırası (ADR-061).</summary>
    public static readonly SuggestionStyle[] AnalysisTones = [SuggestionStyle.Friendly, SuggestionStyle.Flirty, SuggestionStyle.Bold];

    /// <summary>Rahatsızlık sinyalinde yalnızca toparlama tonları (§4.8).</summary>
    private static readonly SuggestionStyle[] RepairTones = [SuggestionStyle.Friendly, SuggestionStyle.Distant];

    /// <summary>Rahatsız/sınır bağlamında flörtöz ve cüretkar ton düzeltmesi kapalıdır (§4.8).</summary>
    public static bool IsToneLocked(SuggestionContext context, RefineAction action)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Signal is OtherPartySignal.Uncomfortable or OtherPartySignal.Boundary
            && action is RefineAction.MoreFlirty or RefineAction.MoreBold;
    }

    /// <summary>Toparlama modunda stil kartları: arkadaşça kartı aynen, cüretkar kartının biçimi mesafeli öneriye; flörtöz kartı düşer.</summary>
    private static IReadOnlyList<StyleCard> RepairCards(IReadOnlyList<StyleCard> cards) =>
        [.. cards.Where(c => c.Tone != SuggestionStyle.Flirty).Select(c => c.Tone == SuggestionStyle.Bold ? c with { Tone = SuggestionStyle.Distant } : c)];

    internal static AnalysisResult Minor(ReplyLanguage language, AgeSource source) => new(
        AnalysisStatus.MinorSuspected, DetectedMode.Unsupported, "other", language, AgeBand.MinorSuspected, source, ConversationStage.None,
        OtherPartySignal.Unknown, [], new SafetyFlags(true, false, false), null, false, null);

    internal static AnalysisResult Declined(ReplyLanguage language) => new(
        AnalysisStatus.Declined, DetectedMode.Unsupported, "other", language, AgeBand.Unknown, AgeSource.Estimated, ConversationStage.None,
        OtherPartySignal.Unknown, [], new SafetyFlags(false, true, false), null, true, null);

    internal static IReadOnlyList<string> RecentOpeners(IReadOnlyList<StyleTrace> history) =>
        [.. history.Select(h => h.Opener).Where(o => o.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>Platform etiketi yalnızca üslup ipucudur; serbest metin allow-list ile sınırlanır.</summary>
    private static string Platform(string? guess)
    {
        var value = guess?.Trim().ToLowerInvariant() ?? string.Empty;
        return PlatformPattern().IsMatch(value) ? value : "other";
    }

    internal static string Sanitize(string text, int maxLength)
    {
        var normalized = TextFeatures.Normalize(text).Replace('\r', ' ').Replace('\n', ' ');
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength];
    }

    internal static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));

    [GeneratedRegex("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 50)]
    private static partial Regex PlatformPattern();
}
