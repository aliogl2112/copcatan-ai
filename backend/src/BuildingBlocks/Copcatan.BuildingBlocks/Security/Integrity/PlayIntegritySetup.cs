using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Auditing;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.PlayIntegrity.v1;
using Google.Apis.PlayIntegrity.v1.Data;
using Google.Apis.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Copcatan.BuildingBlocks.Security.Integrity;

/// <summary>Uç işareti: bu uç geçerli Play Integrity token'ı ister.</summary>
public sealed class RequirePlayIntegrityMetadata
{
    public static readonly RequirePlayIntegrityMetadata Instance = new();

    private RequirePlayIntegrityMetadata()
    {
    }
}

public static class PlayIntegritySetup
{
    public const string HeaderName = "X-Play-Integrity";

    public static IServiceCollection AddCopcatanPlayIntegrity(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var isProduction = environment.IsProduction();
        services.AddOptions<PlayIntegrityOptions>()
            .Bind(configuration.GetSection(PlayIntegrityOptions.SectionName))
            .Validate(o => !isProduction || o.Mode == PlayIntegrityMode.Enforce, "PlayIntegrity:Mode üretimde Enforce olmalı.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.PackageName), "PlayIntegrity:PackageName zorunlu.")
            .Validate(o => o.MaxTokenAge > TimeSpan.Zero && o.MaxTokenAge <= TimeSpan.FromMinutes(10), "PlayIntegrity:MaxTokenAge 0-10 dk olmalı.")
            .ValidateOnStart();
        services.AddSingleton<IPlayIntegrityClient, GooglePlayIntegrityClient>();
        return services;
    }

    public static TBuilder RequirePlayIntegrity<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(RequirePlayIntegrityMetadata.Instance);
        return builder;
    }

    public static IApplicationBuilder UseCopcatanPlayIntegrity(this IApplicationBuilder app) => app.UseMiddleware<PlayIntegrityMiddleware>();
}

internal sealed partial class PlayIntegrityMiddleware(
    RequestDelegate next,
    IPlayIntegrityClient client,
    IConnectionMultiplexer redis,
    IOptionsMonitor<PlayIntegrityOptions> options,
    TimeProvider time,
    ILogger<PlayIntegrityMiddleware> logger)
{
    /// <summary>Gövde yalnızca bellekte tamponlanır (diske yazılmaz; görsel yükü için de geçerli, §3).</summary>
    private const int MaxBufferedBodyBytes = 3 * 1024 * 1024;

    private const int MaxTokenLength = 16 * 1024;

    public async Task InvokeAsync(HttpContext context)
    {
        var o = options.CurrentValue;
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<RequirePlayIntegrityMetadata>() is null || o.Mode == PlayIntegrityMode.Disabled)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // Girişli kullanıcı isteyen uçta kimliksiz istek Google'a gitmeden yetkilendirmede 401 alır (Integrity kotası korunur).
        if (context.User.Identity?.IsAuthenticated != true && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var reason = await VerifyAsync(context, o).ConfigureAwait(false);
        if (reason is not null)
        {
            LogRejected(logger, reason);
            await context.RequestServices.GetRequiredService<IAuditLog>()
                .WriteAsync(new AuditEvent(AuditEventTypes.IntegrityFailed, AuditOutcome.Failure, Reason: reason), context.RequestAborted)
                .ConfigureAwait(false);
            await ApiProblem.WriteAsync(context, StatusCodes.Status403Forbidden, "integrity_failed").ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    private async Task<string?> VerifyAsync(HttpContext context, PlayIntegrityOptions o)
    {
        var token = context.Request.Headers[PlayIntegritySetup.HeaderName].ToString();
        if (token.Length is 0 or > MaxTokenLength || !DeviceIdHeader.TryRead(context, out var deviceId))
        {
            return IntegrityFailureReasons.Missing;
        }

        context.Request.EnableBuffering(MaxBufferedBodyBytes, MaxBufferedBodyBytes);
        byte[] body;
        using (var buffer = new MemoryStream())
        {
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted).ConfigureAwait(false);
            body = buffer.ToArray();
        }

        context.Request.Body.Position = 0;
        var expected = RequestHash.Compute(context.Request.Method, context.Request.Path.Value ?? "/", deviceId, body);
        var verdict = await client.DecodeAsync(token, context.RequestAborted).ConfigureAwait(false);
        var reason = PlayIntegrityEvaluator.Evaluate(verdict, expected, o, time.GetUtcNow());
        if (reason is not null)
        {
            return reason;
        }

        // Aynı token ikinci kez kullanılamaz (replay deposu; Redis yoksa kapalı başarısız olur).
        var replayKey = "pi:" + WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var first = await redis.GetDatabase().StringSetAsync(replayKey, 1, o.MaxTokenAge * 2, When.NotExists).ConfigureAwait(false);
        return first ? null : IntegrityFailureReasons.Replay;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Play Integrity reddi: {Reason}")]
    private static partial void LogRejected(ILogger logger, string reason);
}

/// <summary>Google Play Integrity API <c>decodeIntegrityToken</c> (standard request; şifre çözme Google'da).</summary>
internal sealed partial class GooglePlayIntegrityClient(IOptionsMonitor<PlayIntegrityOptions> options, ILogger<GooglePlayIntegrityClient> logger)
    : IPlayIntegrityClient, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PlayIntegrityService? _service;

    public async Task<IntegrityVerdict?> DecodeAsync(string integrityToken, CancellationToken cancellationToken)
    {
        var service = await GetServiceAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await service.V1
                .DecodeIntegrityToken(new DecodeIntegrityTokenRequest { IntegrityToken = integrityToken }, options.CurrentValue.PackageName)
                .ExecuteAsync(cancellationToken)
                .ConfigureAwait(false);
            var payload = response.TokenPayloadExternal;
            return new IntegrityVerdict(
                payload?.RequestDetails?.RequestPackageName,
                payload?.RequestDetails?.RequestHash,
                payload?.RequestDetails?.TimestampMillis,
                payload?.AppIntegrity?.AppRecognitionVerdict,
                payload?.DeviceIntegrity?.DeviceRecognitionVerdict?.ToArray() ?? [],
                payload?.AccountDetails?.AppLicensingVerdict);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            // Hata metni token içerebilir; yalnızca durum kodu loglanır.
            LogDecodeRejected(logger, (int)ex.HttpStatusCode);
            return null;
        }
    }

    public void Dispose()
    {
        _service?.Dispose();
        _gate.Dispose();
    }

    private async Task<PlayIntegrityService> GetServiceAsync(CancellationToken cancellationToken)
    {
        if (_service is not null)
        {
            return _service;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_service is null)
            {
                var json = options.CurrentValue.ServiceAccountJson;
                var credential = string.IsNullOrWhiteSpace(json)
                    ? await GoogleCredential.GetApplicationDefaultAsync(cancellationToken).ConfigureAwait(false)
                    : CredentialFactory.FromJson<ServiceAccountCredential>(json).ToGoogleCredential();
                _service = new PlayIntegrityService(new BaseClientService.Initializer
                {
                    HttpClientInitializer = credential.CreateScoped(PlayIntegrityService.Scope.Playintegrity),
                    ApplicationName = "copcatan-api",
                });
            }

            return _service;
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Play Integrity token çözülemedi (HTTP {Status})")]
    private static partial void LogDecodeRejected(ILogger logger, int status);
}
