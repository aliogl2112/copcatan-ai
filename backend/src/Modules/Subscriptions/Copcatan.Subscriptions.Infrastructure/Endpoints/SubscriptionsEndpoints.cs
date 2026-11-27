using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Entitlements;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.BuildingBlocks.Usage;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Endpoints;

public sealed record VerifyPurchaseRequest(string? PurchaseToken);

public sealed record RestorePurchasesRequest(IReadOnlyList<string>? PurchaseTokens);

public sealed record QuotaResponse(int Limit, int Remaining, DateTimeOffset? PeriodEndsAt, bool IsTrial);

/// <summary>
/// Abonelik durumu. <c>Status</c>: none, trial, active, grace, on_hold, canceled, expired, revoked.
/// <c>ObfuscatedAccountId</c> satın alımda Play'e verilir (token hesaba bağlanır, ADR-037).
/// </summary>
public sealed record SubscriptionStatusResponse(
    string Status,
    bool Entitled,
    string? Plan,
    DateTimeOffset? ExpiresAt,
    bool AutoRenewing,
    QuotaResponse? Quota,
    string ProductId,
    string PackageName,
    string ObfuscatedAccountId);

public static class BillingErrors
{
    public const string InvalidPurchase = "invalid_purchase";
    public const string PurchasePending = "purchase_pending";
    public const string AccountMismatch = "purchase_account_mismatch";
    public const string OwnedByOther = "purchase_owned_by_other";
    public const string UnknownPlan = "unknown_plan";
    public const string Unavailable = "billing_unavailable";
}

/// <summary><c>/v1/subscriptions</c> (girişli, sahiplik: yalnızca kendi kaydı) ve <c>/v1/play/rtdn</c> (Pub/Sub OIDC imzalı).</summary>
internal static partial class SubscriptionsEndpoints
{
    private const int MaxRestoreTokens = 10;
    private const int MaxRtdnBodyBytes = 64 * 1024;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v1/subscriptions").WithTags("Subscriptions");

        group.MapGet("/me", async (ClaimsPrincipal user, IServiceProvider sp, CancellationToken ct) =>
                TypedResults.Ok(await StatusAsync(sp, user.GetUserId(), ct)))
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapPost("/verify", async (VerifyPurchaseRequest request, ClaimsPrincipal user, SubscriptionService service, IServiceProvider sp, CancellationToken ct) =>
            {
                var userId = user.GetUserId();
                var result = await service.VerifyAsync(userId, request.PurchaseToken, ct);
                return result.Status == VerifyStatus.Ok ? TypedResults.Ok(await StatusAsync(sp, userId, ct)) : Problem(result.Status);
            })
            .RequireRateLimit(RateLimitPolicies.Billing, RateLimitDimension.User);

        group.MapPost("/restore", async (RestorePurchasesRequest request, ClaimsPrincipal user, SubscriptionService service, IServiceProvider sp, CancellationToken ct) =>
            {
                var tokens = request.PurchaseTokens ?? [];
                if (tokens.Count > MaxRestoreTokens)
                {
                    return ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.InvalidPurchase);
                }

                var userId = user.GetUserId();
                var unavailable = false;
                foreach (var token in tokens.Distinct(StringComparer.Ordinal))
                {
                    unavailable |= (await service.VerifyAsync(userId, token, ct)).Status == VerifyStatus.Unavailable;
                }

                var status = await StatusAsync(sp, userId, ct);
                return unavailable && !status.Entitled ? Problem(VerifyStatus.Unavailable) : TypedResults.Ok(status);
            })
            .RequireRateLimit(RateLimitPolicies.Billing, RateLimitDimension.User);

        endpoints.MapPost("/v1/play/rtdn", HandleRtdnAsync).AllowAnonymous().WithTags("Subscriptions").ExcludeFromDescription();
    }

    internal static async Task<SubscriptionStatusResponse> StatusAsync(IServiceProvider sp, Guid userId, CancellationToken ct)
    {
        var o = sp.GetRequiredService<IOptionsMonitor<SubscriptionOptions>>().CurrentValue;
        var db = sp.GetRequiredService<SubscriptionsDbContext>();
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var accountId = PurchaseTokens.AccountId(userId);

        // Uçlarla aynı kapı: yerel AllowAll kipinde de istemci Başlat'ı açabilir (Production'da yalnızca Enforce).
        var entitled = (await sp.GetRequiredService<EntitlementGate>().GetAsync(userId, ct)).Granted;

        var active = await SubscriptionEntitlementService.FindActiveAsync(db, userId, now, ct);
        var latest = active ?? await db.Subscriptions.AsNoTracking().Where(s => s.UserId == userId)
            .OrderByDescending(s => s.ExpiresAt).FirstOrDefaultAsync(ct);
        if (latest is null)
        {
            return new SubscriptionStatusResponse("none", entitled, null, null, false, null, o.ProductId, o.PackageName, accountId);
        }

        QuotaResponse? quota = null;
        if (active is not null)
        {
            var entitlement = SubscriptionEntitlementService.For(active, o);
            var usage = sp.GetRequiredService<IOptionsMonitor<UsageQuotaOptions>>().CurrentValue;
            var used = await sp.GetRequiredService<IUsageQuota>().GetPoolUnitsAsync(entitlement.PoolId!, ct);
            quota = new QuotaResponse(entitlement.PoolAnalysisLimit, usage.RemainingAnalyses(entitlement.PoolAnalysisLimit, used), entitlement.PoolEndsAt, entitlement.IsTrial);
        }

        // İptal edilmiş deneme kullanıcıya "deneme" olarak gösterilir; otomatik yenileme kapalı bilgisi ayrıca döner.
        var status = latest.State == SubscriptionState.Canceled && latest.IsTrialPhase && active is not null
            ? "trial"
            : SubscriptionService.StateCode(latest.State == SubscriptionState.Canceled && active is null ? SubscriptionState.Expired : latest.State);
        return new SubscriptionStatusResponse(
            status, entitled, latest.BasePlanId, latest.ExpiresAt, latest.AutoRenewing, quota, o.ProductId, o.PackageName, accountId);
    }

    private static IResult Problem(VerifyStatus status) => status switch
    {
        VerifyStatus.Pending => ApiProblem.Result(StatusCodes.Status409Conflict, BillingErrors.PurchasePending),
        VerifyStatus.AccountMismatch => ApiProblem.Result(StatusCodes.Status403Forbidden, BillingErrors.AccountMismatch),
        VerifyStatus.OwnedByOther => ApiProblem.Result(StatusCodes.Status409Conflict, BillingErrors.OwnedByOther),
        VerifyStatus.UnknownPlan => ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.UnknownPlan),
        VerifyStatus.Unavailable => new RetryAfterResult(ApiProblem.Result(StatusCodes.Status503ServiceUnavailable, BillingErrors.Unavailable), 10),
        _ => ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.InvalidPurchase),
    };

    /// <summary>
    /// RTDN: imza → gövde → idempotent kayıt (<c>messageId</c> tekil) → Play'den güncel durum. 2xx Pub/Sub'a "alındı" demektir;
    /// geçici hatada 503 döner, Pub/Sub yeniden gönderir. Bozuk/ilgisiz mesaj loglanıp 204 ile düşürülür (zehirli mesaj döngüsü yok).
    /// </summary>
    private static async Task<IResult> HandleRtdnAsync(HttpContext http, PubSubPushVerifier verifier, SubscriptionsDbContext db, SubscriptionService service,
        IOptionsMonitor<SubscriptionOptions> options, TimeProvider time, IAuditLog audit, ILoggerFactory loggers, CancellationToken ct)
    {
        var logger = loggers.CreateLogger(typeof(SubscriptionsEndpoints));
        if (!await verifier.VerifyAsync(http.Request.Headers.Authorization.ToString(), ct))
        {
            await audit.WriteAsync(new AuditEvent(AuditEventTypes.RtdnRejected, AuditOutcome.Failure, Reason: "invalid_signature"), ct);
            return ApiProblem.Result(StatusCodes.Status401Unauthorized, "invalid_push_token");
        }

        var notification = await ReadAsync(http.Request, ct);
        if (notification is null)
        {
            LogDropped(logger, "malformed");
            return TypedResults.NoContent();
        }

        var (messageId, data) = notification.Value;
        if (!string.Equals(data.PackageName, options.CurrentValue.PackageName, StringComparison.Ordinal))
        {
            LogDropped(logger, "package");
            return TypedResults.NoContent();
        }

        var token = data.SubscriptionNotification?.PurchaseToken ?? data.VoidedPurchaseNotification?.PurchaseToken;
        if (data.TestNotification is not null || !PurchaseTokens.IsWellFormed(token))
        {
            return TypedResults.NoContent();
        }

        var hash = PurchaseTokens.Hash(token!);
        var evt = await db.PurchaseEvents.FirstOrDefaultAsync(e => e.MessageId == messageId, ct);
        if (evt?.ProcessedAt is not null)
        {
            return TypedResults.NoContent(); // Aynı mesaj tekrar geldi.
        }

        var now = time.GetUtcNow();
        if (evt is null)
        {
            var type = data.VoidedPurchaseNotification is not null ? VoidedNotificationType : data.SubscriptionNotification!.NotificationType;
            var eventTime = data.EventTimeMillis is { } ms && long.TryParse(ms, NumberStyles.None, CultureInfo.InvariantCulture, out var millis)
                ? DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(millis, 0, 253_402_300_799_999))
                : now;
            evt = PurchaseEvent.Receive(messageId, hash, type, eventTime, now);
            db.PurchaseEvents.Add(evt);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return TypedResults.NoContent(); // Eşzamanlı teslim: diğer istek işliyor.
            }
        }

        var revoke = evt.NotificationType is VoidedNotificationType or SubscriptionRevoked;
        var result = revoke ? await service.RevokeAsync(token!, ct) : await service.SyncAsync(token!, ct);
        if (result == SyncStatus.Unavailable)
        {
            return new RetryAfterResult(ApiProblem.Result(StatusCodes.Status503ServiceUnavailable, BillingErrors.Unavailable), 30);
        }

        evt.MarkProcessed(time.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Play <c>SUBSCRIPTION_REVOKED</c>.</summary>
    private const int SubscriptionRevoked = 12;

    /// <summary>Voided purchase bildirimi için iç tür (Play türleriyle çakışmaz).</summary>
    private const int VoidedNotificationType = 1000;

    private static async Task<(string MessageId, DeveloperNotification Data)?> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxRtdnBodyBytes)
        {
            return null;
        }

        try
        {
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, ct);
            if (buffer.Length > MaxRtdnBodyBytes)
            {
                return null;
            }

            var push = JsonSerializer.Deserialize<PubSubPush>(buffer.ToArray(), Json);
            var messageId = push?.Message?.MessageId;
            if (string.IsNullOrEmpty(messageId) || messageId.Length > PurchaseEvent.MessageIdMaxLength || string.IsNullOrEmpty(push!.Message!.Data))
            {
                return null;
            }

            var data = JsonSerializer.Deserialize<DeveloperNotification>(Convert.FromBase64String(push.Message.Data), Json);
            return data is null ? null : (messageId, data);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return null;
        }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8 };

    private sealed record PubSubPush(PubSubMessage? Message, string? Subscription);

    private sealed record PubSubMessage(string? Data, string? MessageId);

    private sealed record DeveloperNotification(
        string? PackageName,
        string? EventTimeMillis,
        SubscriptionNotification? SubscriptionNotification,
        VoidedPurchaseNotification? VoidedPurchaseNotification,
        JsonElement? TestNotification);

    private sealed record SubscriptionNotification(int NotificationType, string? PurchaseToken);

    private sealed record VoidedPurchaseNotification(string? PurchaseToken, int ProductType);

    private sealed class RetryAfterResult(IResult inner, int seconds) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return inner.ExecuteAsync(httpContext);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RTDN mesajı düşürüldü: {Reason}")]
    private static partial void LogDropped(ILogger logger, string reason);
}
