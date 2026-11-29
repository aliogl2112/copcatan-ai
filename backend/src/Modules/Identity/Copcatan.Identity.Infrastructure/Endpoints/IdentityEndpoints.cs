using System.Security.Claims;
using Copcatan.BuildingBlocks.Accounts;
using Copcatan.BuildingBlocks.Auditing;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Identity.Application.Auth;
using Copcatan.Identity.Infrastructure.Auth;
using Copcatan.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Identity.Infrastructure.Endpoints;

public sealed record NonceResponse(string Nonce, int ExpiresIn);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, string RefreshToken, int RefreshExpiresIn, Guid UserId, bool IsNewUser);

public sealed record MeResponse(Guid Id, DateTimeOffset? AdultConfirmedAt, string? TermsVersion, DateTimeOffset CreatedAt, PreferencesResponse Preferences);

/// <summary><c>PATCH /v1/me/preferences</c> gövdesi; verilmeyen alan değişmez.</summary>
/// <remarks><c>TourCompleted</c> tek yönlüdür (§9): yalnızca <c>true</c> kabul edilir, <c>false</c> 400 döner.</remarks>
public sealed record PreferencesRequest(string? Language, string? Theme, bool? DetectMessageLanguage, bool? TourCompleted = null);

public sealed record PreferencesResponse(string? Language, string? Theme, bool DetectMessageLanguage, bool TourCompleted);

/// <summary><c>GET /v1/me/export</c> belgesi (ADR-050): bölüm adı → modülün verisi.</summary>
public sealed record DataExportResponse(int FormatVersion, DateTimeOffset ExportedAt, Guid UserId, IReadOnlyDictionary<string, object> Sections);

public sealed record DeviceResponse(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt, bool IsCurrent);

/// <summary>
/// <c>/v1/auth</c> (anonim, rate limit + Play Integrity) ve <c>/v1/me</c> (girişli, sahiplik kontrollü).
/// Anonim uçlar açıkça <c>AllowAnonymous</c> ile işaretlenir; geri kalan her uç fallback politikaya düşer.
/// </summary>
internal static class IdentityEndpoints
{
    /// <summary>Belge şeması değişince artar; istemci ve kullanıcı eski dosyayı ayırt eder.</summary>
    public const int DataExportFormatVersion = 1;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/v1/auth").WithTags("Auth");

        auth.MapPost("/nonce", async (AuthNonceStore nonces, CancellationToken ct) =>
                TypedResults.Ok(new NonceResponse(await nonces.IssueAsync(ct), (int)nonces.Lifetime.TotalSeconds)))
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Auth, RateLimitDimension.Ip);

        auth.MapPost("/google", async (GoogleSignInRequest request, HttpContext http, AuthService service, CancellationToken ct) =>
            {
                if (!DeviceIdHeader.TryRead(http, out var deviceId))
                {
                    return ApiProblem.Result(StatusCodes.Status400BadRequest, AuthErrors.InvalidRequest);
                }

                return ToResult(await service.SignInWithGoogleAsync(request, deviceId, ct));
            })
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Auth, RateLimitDimension.Ip)
            .RequireRateLimit(RateLimitPolicies.AuthDevice, RateLimitDimension.Device)
            .RequirePlayIntegrity();

        auth.MapPost("/age-gate/deny", async (HttpContext http, AuthService service, CancellationToken ct) =>
            {
                if (!DeviceIdHeader.TryRead(http, out var deviceId))
                {
                    return ApiProblem.Result(StatusCodes.Status400BadRequest, AuthErrors.InvalidRequest);
                }

                await service.DenyAgeGateAsync(deviceId, ct);
                return (IResult)TypedResults.NoContent();
            })
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Auth, RateLimitDimension.Ip)
            .RequireRateLimit(RateLimitPolicies.AuthDevice, RateLimitDimension.Device)
            .RequirePlayIntegrity();

        auth.MapPost("/refresh", async (RefreshRequest request, HttpContext http, AuthService service, CancellationToken ct) =>
            {
                if (!DeviceIdHeader.TryRead(http, out var deviceId))
                {
                    return ApiProblem.Result(StatusCodes.Status400BadRequest, AuthErrors.InvalidRequest);
                }

                return ToResult(await service.RefreshAsync(request.RefreshToken, deviceId, ct));
            })
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Auth, RateLimitDimension.Ip)
            .RequireRateLimit(RateLimitPolicies.AuthDevice, RateLimitDimension.Device);

        auth.MapPost("/logout", async (ClaimsPrincipal user, AuthService service, CancellationToken ct) =>
            {
                await service.LogoutAsync(user.GetUserId(), user.GetDeviceId(), ct);
                return TypedResults.NoContent();
            })
            .RequireAuthorization(AuthorizationPolicies.User)
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        var me = endpoints.MapGroup("/v1/me")
            .WithTags("Me")
            .RequireAuthorization(AuthorizationPolicies.User)
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        me.MapGet("/", async (ClaimsPrincipal user, IdentityDbContext db, CancellationToken ct) =>
        {
            var userId = user.GetUserId();
            var profile = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId && u.DeletionRequestedAt == null)
                .Select(u => new MeResponse(
                    u.Id,
                    u.AdultConfirmedAt,
                    u.TermsVersion,
                    u.CreatedAt,
                    new PreferencesResponse(u.PreferredLanguage, u.ThemePreference, u.DetectMessageLanguage, u.TourCompletedAt != null)))
                .SingleOrDefaultAsync(ct);
            return profile is null ? ApiProblem.Result(StatusCodes.Status404NotFound, AuthErrors.NotFound) : (IResult)TypedResults.Ok(profile);
        });

        // §10: dil/tema istemcide MMKV'de durur; sunucuya yalnızca tercih olarak yazılır (kısmi güncelleme).
        me.MapPatch("/preferences", async Task<IResult> (PreferencesRequest? request, ClaimsPrincipal user, IdentityDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (request is null || (request.Language is null && request.Theme is null && request.DetectMessageLanguage is null && request.TourCompleted is null)
                || request.TourCompleted == false
                || (request.Language is not null && !Domain.User.SupportedLanguages.Contains(request.Language))
                || (request.Theme is not null && !Domain.User.SupportedThemes.Contains(request.Theme)))
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, AuthErrors.InvalidRequest);
            }

            var userId = user.GetUserId();
            for (var attempt = 0; ; attempt++)
            {
                var entity = await db.Users.SingleOrDefaultAsync(u => u.Id == userId && u.DeletionRequestedAt == null, ct);
                if (entity is null)
                {
                    return ApiProblem.Result(StatusCodes.Status404NotFound, AuthErrors.NotFound);
                }

                var now = clock.GetUtcNow();
                entity.UpdatePreferences(request.Language, request.Theme, request.DetectMessageLanguage, now);
                if (request.TourCompleted == true)
                {
                    entity.CompleteTour(now);
                }

                try
                {
                    await db.SaveChangesAsync(ct);
                    return TypedResults.Ok(new PreferencesResponse(entity.PreferredLanguage, entity.ThemePreference, entity.DetectMessageLanguage, entity.TourCompletedAt is not null));
                }
                catch (DbUpdateConcurrencyException) when (attempt == 0)
                {
                    // Aynı anda giriş/yaş onayı satırı güncellediyse bir kez taze satırla tekrar dene.
                    db.ChangeTracker.Clear();
                }
            }
        });

        me.MapDelete("/", async (ClaimsPrincipal user, AuthService service, CancellationToken ct) =>
            await service.RequestDeletionAsync(user.GetUserId(), user.GetDeviceId(), ct)
                ? (IResult)TypedResults.Accepted((string?)null)
                : ApiProblem.Result(StatusCodes.Status404NotFound, AuthErrors.NotFound));

        // KVKK md. 11 / GDPR md. 15, 20: kullanıcının sunucudaki tüm verisi tek JSON belgede (ADR-050).
        me.MapGet("/export", async Task<IResult> (
            ClaimsPrincipal user, HttpContext http, IdentityDbContext db, IEnumerable<IAccountDataExporter> exporters,
            IAuditLog audit, TimeProvider clock, CancellationToken ct) =>
        {
            var userId = user.GetUserId();
            if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.DeletionRequestedAt == null, ct))
            {
                return ApiProblem.Result(StatusCodes.Status404NotFound, AuthErrors.NotFound);
            }

            // Modüller sırayla: her biri kendi DbContext'ini kullanır, paralel sorgu gerekmez.
            var sections = new SortedDictionary<string, object>(StringComparer.Ordinal);
            foreach (var exporter in exporters)
            {
                sections.Add(exporter.Section, await exporter.ExportAsync(userId, ct));
            }

            await audit.WriteAsync(new AuditEvent(AuditEventTypes.DataExported, AuditOutcome.Success, userId, user.GetDeviceId()), ct);
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers.ContentDisposition = "attachment; filename=\"copcatan-export.json\"";
            return TypedResults.Ok(new DataExportResponse(DataExportFormatVersion, clock.GetUtcNow(), userId, sections));
        }).RequireRateLimit(RateLimitPolicies.DataExport, RateLimitDimension.User);

        me.MapGet("/devices", async (ClaimsPrincipal user, IdentityDbContext db, CancellationToken ct) =>
        {
            var userId = user.GetUserId();
            var current = user.GetDeviceId();
            var devices = await db.Devices.AsNoTracking()
                .Where(d => d.UserId == userId && d.RevokedAt == null)
                .OrderByDescending(d => d.LastSeenAt)
                .Select(d => new DeviceResponse(d.Id, d.CreatedAt, d.LastSeenAt, d.Id == current))
                .ToListAsync(ct);
            return TypedResults.Ok(devices);
        });

        me.MapDelete("/devices/{deviceId:guid}", async (Guid deviceId, ClaimsPrincipal user, AuthService service, CancellationToken ct) =>
            await service.RevokeDeviceAsync(user.GetUserId(), deviceId, ct)
                ? (IResult)TypedResults.NoContent()
                : ApiProblem.Result(StatusCodes.Status404NotFound, AuthErrors.NotFound));
    }

    private static IResult ToResult(AuthOutcome outcome) =>
        outcome.Tokens is { } t
            ? TypedResults.Ok(new TokenResponse(t.AccessToken, "Bearer", t.ExpiresIn, t.RefreshToken, t.RefreshExpiresIn, outcome.UserId, outcome.IsNewUser))
            : ApiProblem.Result(outcome.Status, outcome.Error!);
}
