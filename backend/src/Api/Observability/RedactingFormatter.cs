using Serilog.Events;
using Serilog.Formatting;

namespace Copcatan.Api.Observability;

/// <summary>
/// Exception metnini (<c>@x</c>) yazmadan önce <see cref="SensitiveDataRedactor.Sanitize"/> ile temizler.
/// Örn. SQL Server "duplicate key" mesajı satır değerini (Google <c>sub</c> gibi) içerir (ADR-010).
/// </summary>
internal sealed class RedactingFormatter(ITextFormatter inner) : ITextFormatter
{
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        if (logEvent.Exception is null)
        {
            inner.Format(logEvent, output);
            return;
        }

        var sanitized = new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            new RedactedException(logEvent.Exception),
            logEvent.MessageTemplate,
            logEvent.Properties.Select(p => new LogEventProperty(p.Key, p.Value)),
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default);
        inner.Format(sanitized, output);
    }

    /// <summary>Orijinal exception'ın temizlenmiş metnini taşır; yalnızca loglama içindir, fırlatılmaz.</summary>
#pragma warning disable CA1032, CA1064 // Standart ctor'lar ve public görünürlük gerekmiyor
    private sealed class RedactedException(Exception original)
        : Exception(SensitiveDataRedactor.Sanitize(original.Message))
    {
        private readonly string _text = SensitiveDataRedactor.Sanitize(original.ToString());

        public override string ToString() => _text;
    }
#pragma warning restore CA1032, CA1064
}
