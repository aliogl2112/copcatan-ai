using Copcatan.Api.Hosting;
using Copcatan.Api.Observability;
using Copcatan.BuildingBlocks.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    // Varsayılan gövde limiti küçük; görsel ucu (F3) kendi limitini (≤ 2 MB, §8) uç bazında açar.
    kestrel.Limits.MaxRequestBodySize = 256 * 1024;
});

builder.AddCopcatanObservability();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddCopcatanDatabase(builder.Configuration);
foreach (var module in ModuleCatalog.All)
{
    module.Register(builder.Services, builder.Configuration);
}

var app = builder.Build();

// Migration ayrı iş olarak çalışır, uygulama açılışında değil (ADR-009): `dotnet Copcatan.Api.dll migrate`
if (args.Contains("migrate", StringComparer.OrdinalIgnoreCase))
{
    return await MigrationCommand.RunAsync(app);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
app.UseCopcatanRequestLogging();

app.MapCopcatanHealthChecks();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

await app.RunAsync();
return 0;
