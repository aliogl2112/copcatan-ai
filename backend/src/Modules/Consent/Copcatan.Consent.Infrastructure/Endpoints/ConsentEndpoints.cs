using System.Security.Claims;
using Copcatan.BuildingBlocks.Consent;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Copcatan.Consent.Infrastructure.Endpoints;

public sealed record ConsentItem(string Type, string Version, DateTimeOffset GrantedAt);

public sealed record ConsentsResponse(string RequiredVersion, bool Complete, IReadOnlyList<ConsentItem> Consents);

public sealed record GrantConsentsRequest(string? Version, IReadOnlyList<string>? Types);

/// <summary><c>/v1/me/consents</c>: KVKK açık rıza kaydı (§8, ADR-048). Yalnızca kullanıcının kendi kayıtları.</summary>
internal static class ConsentEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/v1/me/consents")
            .WithTags("Me")
            .RequireAuthorization(AuthorizationPolicies.User)
            .RequireRateLimit(RateLimitPolicies.User, RateLimitDimension.User);

        group.MapGet("/", async (ClaimsPrincipal user, ConsentService consents, CancellationToken ct) =>
            TypedResults.Ok(await ResponseAsync(consents, user.GetUserId(), ct)));

        group.MapPost("/", async Task<IResult> (GrantConsentsRequest? request, ClaimsPrincipal user, ConsentService consents, CancellationToken ct) =>
        {
            var types = request?.Types?.Select(ConsentTypes.Parse).ToList();
            if (request?.Version is null || types is null || types.Count is 0 or > 3 || types.Any(t => t is null))
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, ConsentErrors.InvalidRequest);
            }

            // Kullanıcı eski metni onayladıysa kayıt yazılmaz; istemci güncel metni göstermeli.
            if (!string.Equals(request.Version, consents.RequiredVersion, StringComparison.Ordinal))
            {
                return ApiProblem.Result(StatusCodes.Status409Conflict, ConsentErrors.VersionMismatch);
            }

            var userId = user.GetUserId();
            await consents.GrantAsync(userId, [.. types.Select(t => t!.Value).Distinct()], request.Version, ct);
            return TypedResults.Ok(await ResponseAsync(consents, userId, ct));
        });

        group.MapDelete("/{type}", async Task<IResult> (string type, ClaimsPrincipal user, ConsentService consents, CancellationToken ct) =>
        {
            if (ConsentTypes.Parse(type) is not { } parsed)
            {
                return ApiProblem.Result(StatusCodes.Status400BadRequest, ConsentErrors.InvalidRequest);
            }

            await consents.WithdrawAsync(user.GetUserId(), parsed, ct);
            return TypedResults.NoContent();
        });
    }

    private static async Task<ConsentsResponse> ResponseAsync(ConsentService consents, Guid userId, CancellationToken ct)
    {
        var active = await consents.ActiveAsync(userId, ct);
        var complete = await consents.HasRequiredConsentsAsync(userId, ct);
        return new ConsentsResponse(consents.RequiredVersion, complete, [.. active.Select(r => new ConsentItem(ConsentTypes.Wire(r.Type), r.PolicyVersion, r.GrantedAt))]);
    }
}
