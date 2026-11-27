using System.Security.Claims;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure.Endpoints;

public sealed record FeedbackRequest(string? Tone, bool? Helpful);

public sealed record ReportRequest(string? Tone, string? Text, string? Reason);

public sealed class ContentReportOptions
{
    public const string SectionName = "Suggestions:Reports";

    /// <summary>Bildirilen öneri metninin saklama süresi (inceleme için, ADR-049).</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(90);

    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(6);
}

/// <summary>
/// 👍/👎 ve "Bildir" (§2.4, §4.5, §11, ADR-049). Oyda yalnızca ton ve oy; bildirimde yalnızca bildirilen öneri metni
/// şifreli tutulur. Ekran görüntüsü veya bağlam token'ı alınmaz.
/// </summary>
internal static class FeedbackEndpoints
{
    public const string FeedbackPath = "/v1/suggestions/feedback";
    public const string ReportsPath = "/v1/suggestions/reports";
    public const string TextPurpose = "suggestions.report_text";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapPost("/feedback", async Task<IResult> (FeedbackRequest? request, ClaimsPrincipal user, SuggestionsDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            if (request?.Helpful is not { } helpful || Wire.ParseTone(request.Tone) is not { } tone)
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
            }

            db.Feedback.Add(Feedback.Submit(user.GetUserId(), tone, helpful, time.GetUtcNow()));
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        }).RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapPost("/reports", async Task<IResult> (
            ReportRequest? request, ClaimsPrincipal user, SuggestionsDbContext db, IFieldEncryptor encryptor, IOptions<AiOptions> ai, TimeProvider time, CancellationToken ct) =>
        {
            var text = request?.Text?.Trim();
            if (Wire.ParseTone(request?.Tone) is not { } tone || ParseReason(request?.Reason) is not { } reason
                || string.IsNullOrEmpty(text) || text.Length > ContentReport.MaxTextLength)
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, SuggestionErrors.InvalidRequest);
            }

            var encrypted = encryptor.Protect(text, TextPurpose);
            db.ContentReports.Add(ContentReport.Create(user.GetUserId(), tone, reason, encrypted.Ciphertext, encrypted.KeyVersion, ai.Value.PromptVersion, time.GetUtcNow()));
            await db.SaveChangesAsync(ct);
            return TypedResults.Accepted((string?)null);
        }).RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);
    }

    public static ReportReason? ParseReason(string? value) => value switch
    {
        "sexual" => ReportReason.Sexual,
        "harassment" => ReportReason.Harassment,
        "hate" => ReportReason.Hate,
        "minor" => ReportReason.Minor,
        "self_harm" => ReportReason.SelfHarm,
        "other" => ReportReason.Other,
        _ => null,
    };
}

/// <summary>Saklama süresi dolan bildirimleri siler; birden fazla örnekte zararsız.</summary>
internal sealed partial class ContentReportRetentionWorker(
    IServiceScopeFactory scopes, IOptions<ContentReportOptions> options, TimeProvider time, ILogger<ContentReportRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.SweepInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                var scope = scopes.CreateAsyncScope();
                await using (scope.ConfigureAwait(false))
                {
                    var cutoff = time.GetUtcNow() - options.Value.Retention;
                    await scope.ServiceProvider.GetRequiredService<SuggestionsDbContext>().ContentReports
                        .Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync(stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Bildirim saklama temizliği başarısız")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
