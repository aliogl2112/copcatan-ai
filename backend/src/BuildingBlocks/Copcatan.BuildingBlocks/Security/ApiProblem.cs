using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Copcatan.BuildingBlocks.Security;

/// <summary>Hata yanıtları: problem+json, makine okunur <c>code</c>. Ayrıntı (token, istisna metni) dönmez.</summary>
public static class ApiProblem
{
    public static ProblemHttpResult Result(int statusCode, string code) =>
        TypedResults.Problem(statusCode: statusCode, title: code, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static Task WriteAsync(HttpContext context, int statusCode, string code)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = statusCode;
        return Result(statusCode, code).ExecuteAsync(context);
    }
}
