using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Messaging;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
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

public sealed record PurchaseRequest(string? ProductId, string? PurchaseToken);

public sealed record RestoreRequest(IReadOnlyList<PurchaseRequest>? Purchases);

public sealed record PackageResponse(string ProductId, int Credits);

public sealed record ProfileTierResponse(int MaxScreens, int Cost);

public sealed record CreditCostsResponse(int Analyze, int Refine, int FreeRefinesPerAnalysis, IReadOnlyList<ProfileTierResponse> ProfileTiers);

/// <summary>
/// Mesaj hakkı durumu (ADR-038). <c>Unlimited</c> yalnızca yerel <c>Credits:Mode=Free</c>. Paket hakları ve maliyetler
/// sunucu yapılandırmasından gelir; fiyat yok (Play <c>ProductDetails</c>). <c>ObfuscatedAccountId</c> satın alımda Play'e verilir.
/// </summary>
public sealed record CreditStatusResponse(
    int Balance,
    bool Unlimited,
    IReadOnlyList<PackageResponse> Packages,
    CreditCostsResponse Costs,
    string PackageName,
    string ObfuscatedAccountId);

public sealed record LedgerEntryResponse(string Kind, int Delta, DateTimeOffset CreatedAt);

public static class BillingErrors
{
    public const string InvalidPurchase = "invalid_purchase";
    public const string PurchasePending = "purchase_pending";
    public const string AccountMismatch = "purchase_account_mismatch";
    public const string OwnedByOther = "purchase_owned_by_other";
    public const string UnknownProduct = "unknown_product";
    public const string Unavailable = "billing_unavailable";
}

/// <summary><c>/v1/credits</c> (girişli, yalnızca kendi bakiyesi) ve <c>/v1/play/rtdn</c> (Pub/Sub OIDC imzalı).</summary>
internal static partial class CreditsEndpoints
{
    private const int MaxRestorePurchases = 20;
    private const int MaxRtdnBodyBytes = 64 * 1024;
    private const int LedgerPageSize = 50;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v1/credits").WithTags("Credits");

        group.MapGet("/me", async (ClaimsPrincipal user, IServiceProvider sp, CancellationToken ct) =>
                TypedResults.Ok(await StatusAsync(sp, user.GetUserId(), ct)))
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapGet("/ledger", async (ClaimsPrincipal user, SubscriptionsDbContext db, CancellationToken ct) =>
            {
                var userId = user.GetUserId();
                var entries = await db.CreditLedger.AsNoTracking().Where(e => e.UserId == userId)
                    .OrderByDescending(e => e.CreatedAt).Take(LedgerPageSize)
                    .Select(e => new { e.Kind, e.Delta, e.CreatedAt }).ToListAsync(ct);
                return TypedResults.Ok(entries.Select(e => new LedgerEntryResponse(KindCode(e.Kind), e.Delta, e.CreatedAt)).ToList());
            })
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapPost("/purchases", async (PurchaseRequest request, ClaimsPrincipal user, PurchaseService service, IServiceProvider sp, CancellationToken ct) =>
            {
                var userId = user.GetUserId();
                var status = await service.VerifyAsync(userId, request.ProductId, request.PurchaseToken, ct);
                return status is PurchaseStatus.Credited or PurchaseStatus.AlreadyCredited
                    ? TypedResults.Ok(await StatusAsync(sp, userId, ct))
                    : Problem(status);
            })
            .RequireRateLimit(RateLimitPolicies.Billing, RateLimitDimension.User);

        group.MapPost("/restore", async (RestoreRequest request, ClaimsPrincipal user, PurchaseService service, IServiceProvider sp, CancellationToken ct) =>
            {
                var purchases = request.Purchases ?? [];
                if (purchases.Count > MaxRestorePurchases)
                {
                    return ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.InvalidPurchase);
                }

                var userId = user.GetUserId();
                var unavailable = false;
                foreach (var p in purchases.DistinctBy(p => p.PurchaseToken, StringComparer.Ordinal))
                {
                    unavailable |= await service.VerifyAsync(userId, p.ProductId, p.PurchaseToken, ct) == PurchaseStatus.Unavailable;
                }

                return unavailable ? Problem(PurchaseStatus.Unavailable) : TypedResults.Ok(await StatusAsync(sp, userId, ct));
            })
            .RequireRateLimit(RateLimitPolicies.Billing, RateLimitDimension.User);

        endpoints.MapPost("/v1/play/rtdn", HandleRtdnAsync).AllowAnonymous().WithTags("Credits").ExcludeFromDescription();
    }

    internal static async Task<CreditStatusResponse> StatusAsync(IServiceProvider sp, Guid userId, CancellationToken ct)
    {
        var o = sp.GetRequiredService<IOptionsMonitor<CreditOptions>>().CurrentValue;
        var balance = await sp.GetRequiredService<ICreditWallet>().GetBalanceAsync(userId, ct);
        var unlimited = sp.GetRequiredService<CreditGate>().IsFree;
        return new CreditStatusResponse(
            balance,
            unlimited,
            [.. o.Packages.OrderBy(p => p.Value).Select(p => new PackageResponse(p.Key, p.Value))],
            new CreditCostsResponse(o.Costs.Analyze, o.Costs.Refine, o.FreeRefinesPerAnalysis,
                [.. o.ProfileTiers.OrderBy(t => t.MaxScreens).Select(t => new ProfileTierResponse(t.MaxScreens, t.Cost))]),
            o.PackageName,
            PurchaseTokens.AccountId(userId));
    }

    internal static string KindCode(CreditEntryKind kind) => kind switch
    {
        CreditEntryKind.Welcome => "welcome",
        CreditEntryKind.Purchase => "purchase",
        CreditEntryKind.Consume => "consume",
        CreditEntryKind.ConsumeReversal => "refund",
        CreditEntryKind.Void => "void",
        _ => "other",
    };

    private static IResult Problem(PurchaseStatus status) => status switch
    {
        PurchaseStatus.Pending => ApiProblem.Result(StatusCodes.Status409Conflict, BillingErrors.PurchasePending),
        PurchaseStatus.AccountMismatch => ApiProblem.Result(StatusCodes.Status403Forbidden, BillingErrors.AccountMismatch),
        PurchaseStatus.OwnedByOther => ApiProblem.Result(StatusCodes.Status409Conflict, BillingErrors.OwnedByOther),
        PurchaseStatus.UnknownProduct => ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.UnknownProduct),
        PurchaseStatus.Unavailable => new RetryAfterResult(ApiProblem.Result(StatusCodes.Status503ServiceUnavailable, BillingErrors.Unavailable), 10),
        _ => ApiProblem.Result(StatusCodes.Status400BadRequest, BillingErrors.InvalidPurchase),
    };

    /// <summary>
    /// RTDN: imza → gövde → idempotent kayıt (<c>messageId</c> tekil) + outbox (aynı işlem, ADR-057) → hızlı gönderim. Yalnızca <c>voidedPurchaseNotification</c> hak
    /// düşürür; tek seferlik ürün bildirimleri istemci doğrulamasına bırakılır (kullanıcı eşlemesi orada). 2xx "alındı" demektir;
    /// kayıt başarısızsa (500) Pub/Sub yeniden gönderir; işlem hatasını outbox yeniden dener. Bozuk/ilgisiz mesaj loglanıp 204 ile düşürülür.
    /// </summary>
    private static async Task<IResult> HandleRtdnAsync(HttpContext http, PubSubPushVerifier verifier, SubscriptionsDbContext db, OutboxProcessor processor,
        IOptionsMonitor<CreditOptions> options, TimeProvider time, IAuditLog audit, ILoggerFactory loggers, CancellationToken ct)
    {
        var logger = loggers.CreateLogger(typeof(CreditsEndpoints));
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

        var token = data.VoidedPurchaseNotification?.PurchaseToken;
        if (!PurchaseTokens.IsWellFormed(token))
        {
            return TypedResults.NoContent(); // Test, abonelik veya tek seferlik ürün bildirimi: işlem yok.
        }

        if (await db.PurchaseEvents.AnyAsync(e => e.MessageId == messageId, ct))
        {
            return TypedResults.NoContent(); // Kayıtlı ve outbox'ta: dağıtıcı tamamlar.
        }

        // Bildirim kaydı + outbox mesajı tek SaveChanges (tek işlem): 204 döndüyse iş kaybolmaz (ADR-057).
        var now = time.GetUtcNow();
        var eventTime = data.EventTimeMillis is { } ms && long.TryParse(ms, NumberStyles.None, CultureInfo.InvariantCulture, out var millis)
            ? DateTimeOffset.FromUnixTimeMilliseconds(Math.Clamp(millis, 0, 253_402_300_799_999))
            : now;
        var hash = PurchaseTokens.Hash(token!);
        db.PurchaseEvents.Add(PurchaseEvent.Receive(messageId, hash, VoidedNotificationType, eventTime, now));
        var outbox = OutboxMessage.Create(PurchaseVoidedMessage.Type, new PurchaseVoidedMessage(messageId, Convert.ToHexStringLower(hash)).Serialize(), now);
        db.OutboxMessages.Add(outbox);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return TypedResults.NoContent(); // Eşzamanlı teslim: diğer istek kaydetti.
        }

        // Hızlı yol: hemen gönder. Başarısızsa satır outbox'ta kalır, arka plan dağıtıcısı geri çekilmeyle yeniden dener.
        try
        {
            await processor.ProcessAsync(db, outbox.Id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogDeferred(logger, ex);
        }

        return TypedResults.NoContent();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RTDN outbox hemen gönderilemedi, arka planda denenecek")]
    private static partial void LogDeferred(ILogger logger, Exception exception);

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

    private sealed record DeveloperNotification(string? PackageName, string? EventTimeMillis, VoidedPurchaseNotification? VoidedPurchaseNotification);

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
