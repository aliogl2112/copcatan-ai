using System.Security.Cryptography;
using System.Text.Json;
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
using Copcatan.Suggestions.Application.Profile;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Images;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.Suggestions.Infrastructure.Endpoints;

/// <summary>
/// Profil analizi (§4.10, ADR-039). <c>/profile/notes</c>: kullanıcının "Ekran ekle"siyle tek ekran zarf şifreli gelir,
/// ucuz model not çıkarır, görüntü sıfırlanır; hak düşmez. <c>/profile/generate</c>: kullanıcının Üret'iyle notlardan
/// 3 ilk DM, hak ekran kademesine göre (1/2/3). Notlar yalnızca şifreli <c>profile_token</c> içinde, sunucuda saklanmaz.
/// </summary>
internal static partial class SuggestionsEndpoints
{
    public const string ProfileNotesPath = "/v1/suggestions/profile/notes";
    public const string ProfileGeneratePath = "/v1/suggestions/profile/generate";
    public const int MaxProfileGenerateBody = 64 * 1024;

    private static void MapProfile(RouteGroupBuilder group)
    {
        group.MapPost("/profile/notes", ProfileNotesAsync)
            .WithBodySizeLimit(MaxAnalyzeBody)
            .RequireRateLimit(RateLimitPolicies.SuggestProfileNotes, RateLimitDimension.User, RateLimitDimension.Device)
            .RequirePlayIntegrity();

        group.MapPost("/profile/generate", ProfileGenerateAsync)
            .WithBodySizeLimit(MaxProfileGenerateBody)
            .RequireRateLimit(RateLimitPolicies.SuggestAnalyze, RateLimitDimension.User, RateLimitDimension.Device)
            .RequirePlayIntegrity();
    }

    private static async Task<IResult> ProfileNotesAsync(HttpContext http, CancellationToken ct)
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
        var opened = await envelope.OpenAsync(body, HttpMethods.Post, ProfileNotesPath, ct);
        CryptographicOperations.ZeroMemory(body);
        if (opened.Error is not null)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, opened.Error);
        }

        using var session = opened.Session!;
        var frame = opened.Plaintext!;
        try
        {
            if (!AnalyzeFrame.TryRead<ProfileNotesHeader>(frame, AnalyzeFrame.MaxProfileHeaderLength, out var header, out var image)
                || Wire.ParseLanguage(header!.Language) is not { } language)
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
            }

            if (image.Length > ImageInspector.MaxBytes || ImageInspector.Inspect(image.Span) is not { } info)
            {
                return ApiProblem.Result(StatusCodes.Status415UnsupportedMediaType, SuggestionErrors.UnsupportedImage);
            }

            var tokens = sp.GetRequiredService<ContextTokenService>();
            ProfileSession? previous = null;
            if (header.ProfileToken is not null)
            {
                var (status, opened2) = tokens.OpenProfile(header.ProfileToken, userId, deviceId);
                if (status != ContextTokenStatus.Valid)
                {
                    return ProfileTokenProblem(status);
                }

                previous = opened2;
            }

            var pricing = sp.GetRequiredService<ICreditPricing>();
            var engine = sp.GetRequiredService<ProfileEngine>();
            var maxScreens = engine.MaxScreens(pricing.MaxProfileScreens);
            using var lease = sp.GetRequiredService<LlmBulkhead>().TryEnter();
            if (lease is null)
            {
                return WithRetryAfter(StatusCodes.Status429TooManyRequests, SuggestionErrors.AiBusy, TimeSpan.FromSeconds(2));
            }

            ProfileNotesResult result;
            try
            {
                result = await engine.ExtractNotesAsync(new ProfileScreenInput(previous, image, info.MediaType, null, language), maxScreens, ct);
            }
            catch (LlmUnavailableException)
            {
                return WithRetryAfter(StatusCodes.Status503ServiceUnavailable, SuggestionErrors.AiUnavailable, TimeSpan.FromSeconds(10));
            }
            catch (SuggestionGenerationException)
            {
                return ApiProblem.Result(StatusCodes.Status502BadGateway, SuggestionErrors.GenerationFailed);
            }

            var s = result.Session;
            var keepToken = s.Screens > 0 || s.Locked;
            var lifetime = (int)Math.Max(0, (s.ExpiresAt - sp.GetRequiredService<TimeProvider>().GetUtcNow()).TotalSeconds);
            var response = new ProfileNotesResponse(
                NotesStatus(result.Status), s.Screens, result.Added, maxScreens, s.Locked ? null : pricing.ProfileCost(s.Screens),
                keepToken ? tokens.SealProfile(s, userId, deviceId) : null, keepToken ? lifetime : null);
            return Sealed(envelope, session, response);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(frame);
        }
    }

    private static async Task<IResult> ProfileGenerateAsync(HttpContext http, CancellationToken ct)
    {
        var sp = http.RequestServices;
        var userId = http.User.GetUserId();
        var deviceId = http.User.GetDeviceId();
        if (await GateAsync(sp, userId, ct) is { } gated)
        {
            return gated;
        }

        var body = await ReadBodyAsync(http, MaxProfileGenerateBody, ct);
        if (body is null)
        {
            return ApiProblem.Result(StatusCodes.Status413PayloadTooLarge, SuggestionErrors.InvalidRequest);
        }

        var envelope = sp.GetRequiredService<EnvelopeService>();
        var opened = await envelope.OpenAsync(body, HttpMethods.Post, ProfileGeneratePath, ct);
        if (opened.Error is not null)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, opened.Error);
        }

        using var session = opened.Session!;
        ProfileGenerateRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<ProfileGenerateRequest>(opened.Plaintext, AnalyzeFrame.Json);
        }
        catch (JsonException)
        {
            request = null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(opened.Plaintext);
        }

        if (request is null || request.OtherPartyAge is < 0 or > AgeBands.MaxManualAge)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var tokens = sp.GetRequiredService<ContextTokenService>();
        var (status, profile) = tokens.OpenProfile(request.ProfileToken, userId, deviceId);
        if (status != ContextTokenStatus.Valid)
        {
            return ProfileTokenProblem(status);
        }

        if (profile!.Screens == 0)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.ProfileEmpty);
        }

        var pricing = sp.GetRequiredService<ICreditPricing>();
        if (pricing.ProfileCost(profile.Screens) is not { } cost)
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
        }

        var history = tokens.Open(request.PreviousContextToken, userId, deviceId) is (ContextTokenStatus.Valid, { } previous) ? previous.History : [];
        var input = new ProfileGenerateInput(profile, request.OtherPartyAge, history);

        // Kilitli oturum veya 18 altı elle yaş: model çağrılmaz, hak ve kota harcanmaz (§4.6).
        var chargeable = !profile.Locked && request.OtherPartyAge is not < AgeBands.AdultAge;
        var result = await RunAsync(
            sp, userId, chargeable ? UsageKind.Analysis : null, chargeable ? cost : 0,
            r => r.Analysis.Status == AnalysisStatus.Ok && r.Analysis.Suggestions.Count > 0,
            s => s.GetRequiredService<ProfileEngine>().GenerateAsync(input, ct), ct);
        if (result.Problem is not null)
        {
            return result.Problem;
        }

        var r = result.Value!;
        return Sealed(envelope, session, ToResponse(sp, tokens, r.Analysis, userId, deviceId) with { LowPersonalContent = r.LowPersonalContent });
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult ProfileTokenProblem(ContextTokenStatus status) => ApiProblem.Result(
        StatusCodes.Status400BadRequest, status == ContextTokenStatus.Expired ? SuggestionErrors.ProfileTokenExpired : SuggestionErrors.ProfileTokenInvalid);

    private static string NotesStatus(ProfileNotesStatus status) => status switch
    {
        ProfileNotesStatus.Ok => "ok",
        ProfileNotesStatus.MinorSuspected => "minor_suspected",
        ProfileNotesStatus.Full => "full",
        _ => "unsupported",
    };
}
