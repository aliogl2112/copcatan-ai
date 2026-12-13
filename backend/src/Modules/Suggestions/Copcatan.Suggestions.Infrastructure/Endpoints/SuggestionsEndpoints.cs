using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Copcatan.BuildingBlocks.Consent;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Http;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.BuildingBlocks.Usage;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Images;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Suggestions.Infrastructure.Endpoints;

public static class SuggestionErrors
{
    public const string InvalidRequest = "invalid_request";
    public const string UnsupportedImage = "unsupported_image";
    public const string AiDisabled = "ai_disabled";
    public const string AiBusy = "ai_busy";
    public const string AiUnavailable = "ai_unavailable";
    public const string GenerationFailed = "generation_failed";
    public const string QuotaExceeded = "quota_exceeded";

    public const string ContextTokenInvalid = "context_token_invalid";
    public const string ContextTokenExpired = "context_token_expired";

    /// <summary>Karşı taraf rahatsız/sınır koydu: flörtöz ve cüretkar ton düzeltmesi kapalı (§4.8).</summary>
    public const string ToneLocked = "tone_locked";

    public const string ProfileTokenInvalid = "profile_token_invalid";
    public const string ProfileTokenExpired = "profile_token_expired";

    /// <summary>Üret'e basıldı ama oturumda okunmuş ekran yok.</summary>
    public const string ProfileEmpty = "profile_empty";
}

/// <summary>
/// <c>/v1/suggestions</c>: girişli kullanıcı + Play Integrity + rate limit (kullanıcı/cihaz) + entitlement + kill-switch
/// + günlük kota + bulkhead. İstek ve yanıt gövdesi zarf şifreli (§8). Ekran görüntüsü yalnızca bellekte; iş bitince sıfırlanır.
/// Yalnızca kullanıcı dokununca çağrılır; sunucu kendiliğinden hiçbir şey üretmez.
/// </summary>
internal static partial class SuggestionsEndpoints
{
    public const string AnalyzePath = "/v1/suggestions/analyze";
    public const string RefinePath = "/v1/suggestions/refine";
    public const string EnvelopeKeyPath = "/v1/suggestions/envelope-key";

    /// <summary>Zarf: görsel (≤ 2 MB) base64url + başlık; Play Integrity tamponu ile aynı üst sınır.</summary>
    public const int MaxAnalyzeBody = 3 * 1024 * 1024;
    public const int MaxRefineBody = 32 * 1024;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v1/suggestions").WithTags("Suggestions");

        group.MapGet("/envelope-key", (EnvelopeService envelope) => TypedResults.Json(envelope.PublicKey(), EnvelopeService.Json))
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapPost("/analyze", AnalyzeAsync)
            .WithBodySizeLimit(MaxAnalyzeBody)
            .RequireRateLimit(RateLimitPolicies.SuggestAnalyze, RateLimitDimension.User, RateLimitDimension.Device)
            .RequirePlayIntegrity();

        group.MapPost("/refine", RefineAsync)
            .WithBodySizeLimit(MaxRefineBody)
            .RequireRateLimit(RateLimitPolicies.SuggestRefine, RateLimitDimension.User, RateLimitDimension.Device)
            .RequirePlayIntegrity();

        MapProfile(group);
        FeedbackEndpoints.Map(group);
    }

    private static async Task<IResult> AnalyzeAsync(HttpContext http, CancellationToken ct)
    {
        var sp = http.RequestServices;
        var userId = http.User.GetUserId();
        var deviceId = http.User.GetDeviceId();
        if (await GateAsync(sp, userId, ct) is { } gated)
        {
            return gated;
        }

        var body = await ReadBodyAsync(http, MaxAnalyzeBody, ct);
        if (body is null)
        {
            return ApiProblem.Result(StatusCodes.Status413PayloadTooLarge, SuggestionErrors.InvalidRequest);
        }

        var envelope = sp.GetRequiredService<EnvelopeService>();
        var opened = await envelope.OpenAsync(body, HttpMethods.Post, AnalyzePath, ct);
        CryptographicOperations.ZeroMemory(body);
        if (opened.Error is not null)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, opened.Error);
        }

        using var session = opened.Session!;
        var frame = opened.Plaintext!;
        try
        {
            if (!AnalyzeFrame.TryRead(frame, out var header, out var image)
                || Wire.ParseLanguage(header!.Language) is not { } language
                || header.OtherPartyAge is < 0 or > AgeBands.MaxManualAge
                || Wire.ParseTarget(header.Target) is not { } target
                || Wire.ParseGoal(header.Goal) is not { } goal
                || Wire.ParseGender(header.UserGender) is not { } userGender
                || Wire.ParseGender(header.OtherGender) is not { } otherGender
                || !ValidPoint(target, header.SelectedPoint))
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
            }

            if (image.Length > ImageInspector.MaxBytes || ImageInspector.Inspect(image.Span) is not { } info)
            {
                return ApiProblem.Result(StatusCodes.Status415UnsupportedMediaType, SuggestionErrors.UnsupportedImage);
            }

            var tokens = sp.GetRequiredService<ContextTokenService>();
            var history = tokens.Open(header.PreviousContextToken, userId, deviceId) is (ContextTokenStatus.Valid, { } previous) ? previous.History : [];
            var input = new AnalyzeInput(image, info.MediaType, null, language, header.DetectLanguage, header.OtherPartyAge, history)
            {
                Target = target,
                SelectedPoint = target == ChatTarget.Selected ? new NormalizedPoint(header.SelectedPoint!.X, header.SelectedPoint.Y) : null,
                Goal = goal,
                RequestedMode = Wire.ParseRequestedMode(header.Mode),
                UserGender = userGender,
                OtherGender = otherGender,
            };

            // 18 altı elle yaş: model çağrılmaz, kota harcanmaz (§4.6).
            var chargeable = header.OtherPartyAge is not < AgeBands.AdultAge;
            var pricing = sp.GetRequiredService<ICreditPricing>();
            var result = await RunAsync(
                sp, userId, chargeable ? UsageKind.Analysis : null, chargeable ? pricing.AnalyzeCost : 0,
                r => r.Status == AnalysisStatus.Ok && r.Suggestions.Count > 0, s => s.GetRequiredService<SuggestionEngine>().AnalyzeAsync(input, ct), ct);
            if (result.Problem is not null)
            {
                return result.Problem;
            }

            return Sealed(envelope, session, ToResponse(sp, tokens, result.Value!, userId, deviceId));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(frame);
        }
    }

    private static async Task<IResult> RefineAsync(HttpContext http, CancellationToken ct)
    {
        var sp = http.RequestServices;
        var userId = http.User.GetUserId();
        var deviceId = http.User.GetDeviceId();
        if (await GateAsync(sp, userId, ct) is { } gated)
        {
            return gated;
        }

        var body = await ReadBodyAsync(http, MaxRefineBody, ct);
        if (body is null)
        {
            return ApiProblem.Result(StatusCodes.Status413PayloadTooLarge, SuggestionErrors.InvalidRequest);
        }

        var envelope = sp.GetRequiredService<EnvelopeService>();
        var opened = await envelope.OpenAsync(body, HttpMethods.Post, RefinePath, ct);
        if (opened.Error is not null)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, opened.Error);
        }

        using var session = opened.Session!;
        RefineRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<RefineRequest>(opened.Plaintext, AnalyzeFrame.Json);
        }
        catch (JsonException)
        {
            request = null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(opened.Plaintext);
        }

        if (request?.Action == Wire.CorrectSpeakerAction)
        {
            return await CorrectSpeakerAsync(sp, envelope, session, request, userId, deviceId, ct);
        }

        if (request is null || Wire.ParseAction(request.Action) is not { } action || request.SuggestionId is null
            || request.CurrentText is null || request.CurrentText.Length > new SuggestionEngineOptions().MaxCurrentTextLength)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var tokens = sp.GetRequiredService<ContextTokenService>();
        var (status, context) = tokens.Open(request.ContextToken, userId, deviceId);
        if (status != ContextTokenStatus.Valid)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, status == ContextTokenStatus.Expired ? SuggestionErrors.ContextTokenExpired : SuggestionErrors.ContextTokenInvalid);
        }

        // Kart yoksa veya düğme o kartta yoksa (ör. arkadaşça kartta "daha cüretkar", ADR-061) hak harcanmadan 400.
        var card = context!.Cards.FirstOrDefault(c => string.Equals(c.Id, request.SuggestionId, StringComparison.Ordinal));
        if (card is null)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        if (SuggestionEngine.IsToneLocked(context, action))
        {
            return ApiProblem.Result(StatusCodes.Status409Conflict, SuggestionErrors.ToneLocked);
        }

        if (!card.Level.Allows(action))
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var input = new RefineInput(context, request.SuggestionId, request.CurrentText, action);
        var cost = sp.GetRequiredService<ICreditPricing>().RefineCost(context.RefinesUsed);
        var result = await RunAsync(
            sp, userId, UsageKind.Refine, cost, r => r.Status == RefineStatus.Ok && r.Suggestion is not null, s => s.GetRequiredService<SuggestionEngine>().RefineAsync(input, ct), ct);
        if (result.Problem is not null)
        {
            return result.Problem;
        }

        var r = result.Value!;
        var lifetime = (int)Math.Max(0, (r.Context.ExpiresAt - sp.GetRequiredService<TimeProvider>().GetUtcNow()).TotalSeconds);
        var response = new RefineResponse(
            r.Status == RefineStatus.Ok ? "ok" : "declined", r.Suggestion is null ? null : Dto(r.Suggestion), Dto(r.Safety), r.CeilingNote, r.CeilingReached,
            tokens.Seal(r.Context with { RefinesUsed = context.RefinesUsed + 1 }, userId, deviceId), lifetime);
        return Sealed(envelope, session, response);
    }

    /// <summary>
    /// Konuşan düzeltmesi (§4.3, ADR-041): ekran gönderilmez; bağlamdaki son sıranın konuşanı kullanıcının cevabıyla
    /// değiştirilip 3 öneri yeniden üretilir. Ton düzeltme gibi ücretlendirilir (analiz başına ilk ücretsiz hak sayacı).
    /// Yanıt analiz yanıtıyla aynı biçimdedir.
    /// </summary>
    private static async Task<IResult> CorrectSpeakerAsync(
        IServiceProvider sp, EnvelopeService envelope, EnvelopeSession session, RefineRequest request, Guid userId, Guid deviceId, CancellationToken ct)
    {
        if (Wire.ParseSpeaker(request.Speaker) is not ({ } speaker and not Speaker.Unknown))
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var tokens = sp.GetRequiredService<ContextTokenService>();
        var (status, context) = tokens.Open(request.ContextToken, userId, deviceId);
        if (status != ContextTokenStatus.Valid)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, status == ContextTokenStatus.Expired ? SuggestionErrors.ContextTokenExpired : SuggestionErrors.ContextTokenInvalid);
        }

        if (!SuggestionEngine.CanCorrectSpeaker(context!))
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var cost = sp.GetRequiredService<ICreditPricing>().RefineCost(context!.RefinesUsed);
        var result = await RunAsync(
            sp, userId, UsageKind.Refine, cost, r => r.Status == AnalysisStatus.Ok && r.Suggestions.Count > 0,
            s => s.GetRequiredService<SuggestionEngine>().CorrectSpeakerAsync(context, speaker, ct), ct);
        if (result.Problem is not null)
        {
            return result.Problem;
        }

        var r = result.Value!;
        var counted = r.Context is null ? r : r with { Context = r.Context with { RefinesUsed = context.RefinesUsed + 1 } };
        return Sealed(envelope, session, ToResponse(sp, tokens, counted, userId, deviceId));
    }

    private static AnalyzeResponse ToResponse(IServiceProvider sp, ContextTokenService tokens, AnalysisResult r, Guid userId, Guid deviceId)
    {
        var lifetime = r.Context is null ? (int?)null : (int)Math.Max(0, (r.Context.ExpiresAt - sp.GetRequiredService<TimeProvider>().GetUtcNow()).TotalSeconds);
        return new AnalyzeResponse(
            Status(r.Status), Wire.Mode(r.Mode), r.Platform, Wire.Language(r.Language), Wire.Age(r.AgeBand), Wire.AgeSourceName(r.AgeSource),
            Wire.Stage(r.Stage), Wire.Signal(r.Signal), [.. r.Suggestions.Select(Dto)], Dto(r.Safety), r.ExitAdvice, r.CeilingNote,
            r.Context is null ? null : tokens.Seal(r.Context, userId, deviceId), lifetime,
            [.. r.Turns.Select(t => new TurnDto(Wire.SpeakerName(t.Speaker), t.TextShort))], Wire.Confidence(r.SpeakerConfidence),
            Wire.ReplyTargetName(r.ReplyTarget), Wire.Goal(r.Goal), Wire.GoalStatusName(r.GoalStatus));
    }

    private static bool ValidPoint(ChatTarget target, PointDto? point) => target == ChatTarget.General
        ? point is null
        : point is not null && NormalizedPoint.IsValid(point.X, point.Y);

    /// <summary>
    /// Kill-switch (uzaktan) ve KVKK açık rıza (ADR-048); gövde okunmadan önce, ekran görüntüsü işlenmeden. Hak kontrolü
    /// üretimden hemen önce <see cref="RunAsync"/>'te yapılır.
    /// </summary>
    private static async Task<IResult?> GateAsync(IServiceProvider sp, Guid userId, CancellationToken ct)
    {
        var settings = await sp.GetRequiredService<AiRuntime>().GetAsync(ct);
        if (!settings.Enabled)
        {
            return WithRetryAfter(StatusCodes.Status503ServiceUnavailable, SuggestionErrors.AiDisabled, TimeSpan.FromSeconds(60));
        }

        return await sp.GetRequiredService<IConsentGate>().HasRequiredConsentsAsync(userId, ct)
            ? null
            : ApiProblem.Result(StatusCodes.Status403Forbidden, ConsentErrors.Required);
    }

    /// <summary>
    /// Günlük kota → mesaj hakkı → bulkhead → motor (ADR-038). Hata veya öneri çıkmayan sonuçta (<paramref name="charge"/>
    /// false) hak iade edilir; kullanıcı yalnızca başarılı üretim için öder.
    /// </summary>
    private static async Task<(T? Value, IResult? Problem)> RunAsync<T>(
        IServiceProvider sp, Guid userId, UsageKind? kind, int creditCost, Func<T, bool> charge, Func<IServiceProvider, Task<T>> run, CancellationToken ct)
        where T : class
    {
        var quota = sp.GetRequiredService<IUsageQuota>();
        var credits = sp.GetRequiredService<CreditGate>();
        var reservation = kind is { } k
            ? await quota.TryReserveAsync(userId, k, await credits.DailyLimitAsync(userId, ct), ct)
            : QuotaReservation.Unlimited;
        if (!reservation.Allowed)
        {
            return (null, WithRetryAfter(StatusCodes.Status429TooManyRequests, SuggestionErrors.QuotaExceeded, reservation.RetryAfter));
        }

        var credit = await credits.TryReserveAsync(userId, creditCost, $"gen:{Guid.NewGuid():N}", ct);
        if (!credit.Allowed)
        {
            await quota.RefundAsync(reservation, CancellationToken.None);
            return (null, ApiProblem.Result(StatusCodes.Status402PaymentRequired, CreditGate.InsufficientCode));
        }

        async Task RefundAllAsync()
        {
            await quota.RefundAsync(reservation, CancellationToken.None);
            await credits.RefundAsync(credit, CancellationToken.None);
        }

        using var lease = sp.GetRequiredService<LlmBulkhead>().TryEnter();
        if (lease is null)
        {
            await RefundAllAsync();
            return (null, WithRetryAfter(StatusCodes.Status429TooManyRequests, SuggestionErrors.AiBusy, TimeSpan.FromSeconds(2)));
        }

        try
        {
            var value = await run(sp);
            if (!charge(value))
            {
                await credits.RefundAsync(credit, CancellationToken.None);
            }

            return (value, null);
        }
        catch (LlmUnavailableException)
        {
            await RefundAllAsync();
            return (null, WithRetryAfter(StatusCodes.Status503ServiceUnavailable, SuggestionErrors.AiUnavailable, TimeSpan.FromSeconds(10)));
        }
        catch (SuggestionGenerationException)
        {
            await RefundAllAsync();
            return (null, ApiProblem.Result(StatusCodes.Status502BadGateway, SuggestionErrors.GenerationFailed));
        }
        catch (OperationCanceledException)
        {
            await RefundAllAsync();
            throw;
        }
    }

    /// <summary>Gövdeyi belleğe okur (diske değil); sınırı aşarsa <c>null</c>.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpContext http, int limit, CancellationToken ct)
    {
        if (http.Request.ContentLength > limit)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await http.Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        var bytes = buffer.ToArray();
        CryptographicOperations.ZeroMemory(buffer.GetBuffer());
        return bytes;
    }

    private static JsonHttpResult<EnvelopeResponse> Sealed<T>(EnvelopeService envelope, EnvelopeSession session, T response)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(response, AnalyzeFrame.Json);
        try
        {
            return TypedResults.Json(envelope.Seal(session, plaintext), EnvelopeService.Json);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static RetryAfterResult WithRetryAfter(int status, string code, TimeSpan retryAfter) => new RetryAfterResult(ApiProblem.Result(status, code), retryAfter);

    private static string Status(AnalysisStatus status) => status switch
    {
        AnalysisStatus.Ok => "ok",
        AnalysisStatus.MinorSuspected => "minor_suspected",
        AnalysisStatus.Unsupported => "unsupported",
        AnalysisStatus.Boundary => "boundary",
        _ => "declined",
    };

    private static SuggestionDto Dto(Suggestion s) => new(s.Id, Wire.Tone(s.Tone), s.Text);

    private static SafetyDto Dto(SafetyFlags s) => new(s.MinorSuspected, s.ExplicitOrHarmful, s.SensitiveUnrelatedScreen);

    private sealed class RetryAfterResult(IResult inner, TimeSpan retryAfter) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return inner.ExecuteAsync(httpContext);
        }
    }
}
