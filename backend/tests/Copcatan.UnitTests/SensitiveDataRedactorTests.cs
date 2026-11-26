using System.Globalization;
using Copcatan.Api.Observability;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace Copcatan.UnitTests;

public sealed class SensitiveDataRedactorTests
{
    private const string Redacted = SensitiveDataRedactor.Redacted;

    [Fact]
    public void Hassas_adli_ozellik_gizlenir_ve_mesajda_gorunmez()
    {
        var events = Capture(log => log.Information("Giriş: {Email}", "kisi@example.com"));

        var e = Assert.Single(events);
        Assert.Equal(Redacted, Scalar(e, "Email"));
        Assert.DoesNotContain("kisi@example.com", e.RenderMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SuggestionText")]
    [InlineData("ScreenshotBase64")]
    [InlineData("RefreshToken")]
    [InlineData("Authorization")]
    [InlineData("PromptBody")]
    [InlineData("IdToken")]
    [InlineData("IntegrityToken")]
    [InlineData("IntegrityVerdict")]
    [InlineData("GoogleSubject")]
    [InlineData("DeviceIdentifier")]
    [InlineData("X-Device-Id")]
    [InlineData("Nonce")]
    public void Hassas_ad_kaliplari_gizlenir(string propertyName)
    {
        var events = Capture(log => log.ForContext(propertyName, "gizli-deger").Information("olay"));

        Assert.Equal(Redacted, Scalar(Assert.Single(events), propertyName));
    }

    [Fact]
    public void Masum_ozellik_korunur()
    {
        var events = Capture(log => log.Information("HTTP {RequestPath} -> {StatusCode}", "/health/live", 200));

        var e = Assert.Single(events);
        Assert.Equal("/health/live", Scalar(e, "RequestPath"));
        Assert.Equal(200, Scalar(e, "StatusCode"));
    }

    [Fact]
    public void Deger_icindeki_eposta_gizlenir()
    {
        var events = Capture(log => log.Information("Not: {Note}", "iletişim adresi kisi@example.com"));

        Assert.Equal($"iletişim adresi {Redacted}", Scalar(Assert.Single(events), "Note"));
    }

    [Fact]
    public void Deger_icindeki_jwt_gizlenir()
    {
        // Kaynakta tam JWT literal'i yok (gitleaks): çalışma anında birleştirilir.
        var jwt = string.Join('.', "eyJhbGciOiJIUzI1NiJ9", "eyJzdWIiOiIxIn0", "c2ln");

        var events = Capture(log => log.Information("Değer {Value}", jwt));

        Assert.Equal(Redacted, Scalar(Assert.Single(events), "Value"));
    }

    [Fact]
    public void Uzun_base64_ve_data_uri_gizlenir()
    {
        var longBase64 = new string('A', 300);

        var events = Capture(log => log.Information("{First} {Second}", longBase64, "data:image/png;base64,iVBOR"));

        var e = Assert.Single(events);
        Assert.Equal(Redacted, Scalar(e, "First"));
        Assert.Equal(Redacted, Scalar(e, "Second"));
    }

    [Fact]
    public void Ic_ice_yapi_ve_sozlukte_hassas_alan_gizlenir()
    {
        var request = new { Path = "/v1/suggestions", Image = "ham-gorsel", User = new { Email = "kisi@example.com", Plan = "monthly" } };
        var headers = new Dictionary<string, string> { ["Authorization"] = "Bearer x", ["Accept"] = "application/json" };

        var events = Capture(log => log.Information("{@Request} {@Headers}", request, headers));

        var e = Assert.Single(events);
        var structure = Assert.IsType<StructureValue>(e.Properties["Request"]);
        Assert.Equal("/v1/suggestions", ((ScalarValue)Prop(structure, "Path")).Value);
        Assert.Equal(Redacted, ((ScalarValue)Prop(structure, "Image")).Value);
        var user = Assert.IsType<StructureValue>(Prop(structure, "User"));
        Assert.Equal(Redacted, ((ScalarValue)Prop(user, "Email")).Value);
        Assert.Equal("monthly", ((ScalarValue)Prop(user, "Plan")).Value);

        var dictionary = Assert.IsType<DictionaryValue>(e.Properties["Headers"]);
        Assert.Equal(Redacted, ((ScalarValue)dictionary.Elements.Single(kv => (string)kv.Key.Value! == "Authorization").Value).Value);
        Assert.Equal("application/json", ((ScalarValue)dictionary.Elements.Single(kv => (string)kv.Key.Value! == "Accept").Value).Value);
        Assert.DoesNotContain("kisi@example.com", e.RenderMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Sql_duplicate_key_satir_degeri_gizlenir()
    {
        const string sql = "Cannot insert duplicate key row in object 'identity.Users' with unique index 'IX_Users_GoogleSubject'. The duplicate key value is (sub-123456).";

        var sanitized = SensitiveDataRedactor.Sanitize(sql);

        Assert.DoesNotContain("sub-123456", sanitized, StringComparison.Ordinal);
        Assert.Contains("IX_Users_GoogleSubject", sanitized, StringComparison.Ordinal);
        Assert.EndsWith($"value is ({Redacted}).", sanitized, StringComparison.Ordinal);
    }

    [Fact]
    public void Exception_metni_yazilirken_temizlenir()
    {
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var formatter = new RedactingFormatter(new RenderedCompactJsonFormatter());
        using var logger = new LoggerConfiguration().WriteTo.Sink(new FormatterSink(formatter, output)).CreateLogger();

        logger.Error(new InvalidOperationException("Truncated value: 'kisi@example.com'."), "Kayıt hatası");

        var json = output.ToString();
        Assert.DoesNotContain("kisi@example.com", json, StringComparison.Ordinal);
        Assert.Contains("Truncated value: '[REDACTED]'.", json, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Hassas_olmayan_benzer_adlar_korunur()
    {
        var events = Capture(log => log.Information("{ContentRoot} {DbContext}", "/app", "IdentityDbContext"));

        var e = Assert.Single(events);
        Assert.Equal("/app", Scalar(e, "ContentRoot"));
        Assert.Equal("IdentityDbContext", Scalar(e, "DbContext"));
    }

    private static List<LogEvent> Capture(Action<ILogger> write)
    {
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .Enrich.With<SensitiveDataRedactor>()
            .WriteTo.Sink(sink)
            .CreateLogger();
        write(logger);
        return sink.Events;
    }

    private static object? Scalar(LogEvent e, string name) => Assert.IsType<ScalarValue>(e.Properties[name]).Value;

    private static LogEventPropertyValue Prop(StructureValue structure, string name) =>
        structure.Properties.Single(p => p.Name == name).Value;

    private sealed class FormatterSink(ITextFormatter formatter, TextWriter output) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => formatter.Format(logEvent, output);
    }

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }
}
