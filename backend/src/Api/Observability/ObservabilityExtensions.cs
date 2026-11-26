using Copcatan.Api.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Copcatan.Api.Observability;

/// <summary>Serilog + OpenTelemetry (ADR-010). Görsel, öneri metni ve PII loglanmaz.</summary>
internal static class ObservabilityExtensions
{
    public const string ServiceName = "copcatan-api";

    public static WebApplicationBuilder AddCopcatanObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .ReadFrom.Configuration(builder.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Service", ServiceName)
                // Redaksiyon en son enricher: önceki tüm özellikleri görür.
                .Enrich.With<SensitiveDataRedactor>()
                .WriteTo.Console(new RedactingFormatter(new RenderedCompactJsonFormatter()));
            // DI'a eklenen ek sink'ler (testte redaksiyon doğrulaması); üretimde kayıt yok.
            foreach (var sink in services.GetServices<ILogEventSink>())
            {
                logger.WriteTo.Sink(sink);
            }
        });

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                serviceName: ServiceName,
                serviceVersion: typeof(ObservabilityExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o => o.Filter = context => !IsHealthPath(context.Request.Path))
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            openTelemetry.UseOtlpExporter();
        }

        return builder;
    }

    /// <summary>İstek logu: yöntem, yol (sorgu dizesi hariç), durum, süre. Gövde ve başlık yok.</summary>
    public static IApplicationBuilder UseCopcatanRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} -> {StatusCode} ({Elapsed:0.0} ms)";
            options.IncludeQueryInRequestPath = false;
            options.GetLevel = (context, _, exception) =>
                exception is not null || context.Response.StatusCode >= StatusCodes.Status500InternalServerError
                    ? LogEventLevel.Error
                    : IsHealthPath(context.Request.Path) ? LogEventLevel.Verbose : LogEventLevel.Information;
        });

    private static bool IsHealthPath(PathString path) =>
        path.StartsWithSegments(HealthEndpoints.LivePath, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(HealthEndpoints.ReadyPath, StringComparison.OrdinalIgnoreCase);
}
