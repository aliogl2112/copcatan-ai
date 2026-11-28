using Copcatan.Api.Hosting;
using Copcatan.Api.Observability;
using Copcatan.BuildingBlocks.Caching;
using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Http;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.RateLimiting;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Identity.Infrastructure.Admin;
using Copcatan.Subscriptions.Infrastructure.Billing;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    // Varsayılan gövde limiti küçük; görsel ucu kendi limitini (görsel ≤ 2 MB, zarfla ≤ 3 MB, §8) uç metadata'sıyla açar.
    kestrel.Limits.MaxRequestBodySize = 256 * 1024;
});

builder.AddCopcatanObservability();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();
builder.Services.AddCopcatanBadRequestHandling();
builder.Services.AddOpenApi();
builder.Services.AddCopcatanForwardedHeaders(builder.Configuration);
builder.Services.AddCopcatanDatabase(builder.Configuration);
builder.Services.AddCopcatanRedis(builder.Configuration);
builder.Services.AddCopcatanFieldEncryption(builder.Configuration, builder.Environment);
builder.Services.AddCopcatanAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddCopcatanRateLimiting(builder.Configuration);
builder.Services.AddCopcatanPlayIntegrity(builder.Configuration, builder.Environment);
builder.Services.AddCopcatanEnvelope(builder.Configuration, builder.Environment);
builder.Services.AddCopcatanCredits(builder.Configuration, builder.Environment);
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

// Anahtar rotasyonu (ADR-013): yeni DEK üretir, KEK ile sarılmış hâlini yazar. `dotnet Copcatan.Api.dll generate-data-key`
if (args.Contains("generate-data-key", StringComparer.OrdinalIgnoreCase))
{
    return await KeyCommand.RunAsync(app);
}

// Yaş beyanı yanlış çıkan hesabı kapatma yalnızca yöneticide (ADR-054): `account-close-underage <userId>`
if (args.Contains(UnderageAccountClosure.Verb, StringComparer.OrdinalIgnoreCase))
{
    return await UnderageAccountClosure.RunAsync(app.Services, args, Console.Out, app.Lifetime.ApplicationStopping);
}

// Kara liste yönetimi yalnızca yöneticide (ADR-038): `credits-blocklist`, `credits-unblock <index-hex>`
if (args.Any(a => a is CreditAdminCommand.ListVerb or CreditAdminCommand.UnblockVerb))
{
    return await CreditAdminCommand.RunAsync(app.Services, args, Console.Out, app.Lifetime.ApplicationStopping);
}

app.UseCopcatanForwardedHeaders();
// İstek logu exception handler'ın dışında: istemci hatasına çevrilen istisna 400 olarak loglanır, 500 değil (ADR-058).
app.UseCopcatanRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();

// Sıra: uç gövde limiti → kimlik → rate limit (kullanıcı boyutu için kimlik gerekir) → Play Integrity (dış çağrı, sınırdan sonra) → yetki.
app.UseRouting();
app.UseCopcatanRequestSizeLimits();
app.UseAuthentication();
app.UseCopcatanRateLimiting();
app.UseCopcatanPlayIntegrity();
app.UseAuthorization();

app.MapCopcatanHealthChecks();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

foreach (var module in ModuleCatalog.All)
{
    module.MapEndpoints(app);
}

await app.RunAsync();
return 0;
