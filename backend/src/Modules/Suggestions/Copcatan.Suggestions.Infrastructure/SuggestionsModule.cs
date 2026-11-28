using Copcatan.BuildingBlocks;
using Copcatan.BuildingBlocks.Accounts;
using Copcatan.BuildingBlocks.Persistence;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Profile;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Copcatan.Suggestions.Infrastructure.Persistence;
using Copcatan.Suggestions.Infrastructure.Prompts;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure;

public sealed class SuggestionsModule : IModule
{
    public string Name => "Suggestions";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SuggestionsDbContext>(SuggestionsDbContext.Schema);

        services.AddOptions<AiOptions>()
            .Bind(configuration.GetSection(AiOptions.SectionName))
            .Validate<IHostEnvironment>((o, env) => SecurityEnvironment.AllowsEphemeralKeys(env) || !string.IsNullOrWhiteSpace(o.ApiKey), "Ai:ApiKey tanımlı değil.")
            .Validate(o => o.AttemptTimeout > TimeSpan.Zero && o.AttemptTimeout <= TimeSpan.FromMinutes(2), "Ai:AttemptTimeout 0-2 dk olmalı.")
            .Validate(o => o.MaxConcurrentCalls > 0 && o.TransientRetries is >= 0 and <= 3, "Ai eşzamanlılık/yeniden deneme ayarı geçersiz.")
            .Validate(o => o.Effort is "low" or "medium" or "high" or "xhigh" or "max", "Ai:Effort geçersiz.")
            .ValidateOnStart();
        services.AddOptions<ContextTokenOptions>()
            .Bind(configuration.GetSection(ContextTokenOptions.SectionName))
            .Validate<IHostEnvironment>((o, env) => SecurityEnvironment.AllowsEphemeralKeys(env) || o.Keys.Count > 0, "Suggestions:ContextToken:Keys tanımlı değil.")
            .ValidateOnStart();
        services.AddOptions<SuggestionEngineOptions>().Bind(configuration.GetSection("Suggestions:Engine"));

        services.AddSingleton<IPromptLibrary, FilePromptLibrary>();
        services.AddSingleton<PromptComposer>();
        services.AddSingleton<ILlmModelClient, AnthropicModelClient>();
        services.AddSingleton<AiRuntime>();
        services.AddSingleton<IVisionLlmClient, ResilientVisionLlmClient>();
        services.AddSingleton<LlmBulkhead>();
        services.AddSingleton<ContextTokenService>();
        services.AddSingleton(sp => new SuggestionEngine(
            sp.GetRequiredService<IVisionLlmClient>(),
            sp.GetRequiredService<PromptComposer>(),
            sp.GetRequiredService<IOptions<SuggestionEngineOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));
        services.AddOptions<ProfileOptions>()
            .Bind(configuration.GetSection(ProfileOptions.SectionName))
            .Validate(o => o.MaxScreens > 0 && o.MaxNotes > 0 && o.MaxNotesPerScreen > 0 && o.MaxNoteLength is > 0 and <= 200, "Profile ayarları geçersiz.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.NotesModel), "Profile:NotesModel tanımlı değil.")
            .ValidateOnStart();
        services.AddSingleton(sp => new ProfileEngine(
            sp.GetRequiredService<IVisionLlmClient>(),
            sp.GetRequiredService<PromptComposer>(),
            sp.GetRequiredService<IOptions<ProfileOptions>>().Value,
            sp.GetRequiredService<IOptions<SuggestionEngineOptions>>().Value,
            sp.GetRequiredService<TimeProvider>()));
        services.AddScoped<IAccountDataEraser, FeedbackEraser>();
        services.AddScoped<IAccountDataExporter, FeedbackExporter>();
        services.AddOptions<ContentReportOptions>()
            .Bind(configuration.GetSection(ContentReportOptions.SectionName))
            .Validate(o => o.Retention > TimeSpan.Zero && o.Retention <= TimeSpan.FromDays(365) && o.SweepInterval > TimeSpan.Zero, "Suggestions:Reports ayarları geçersiz.")
            .ValidateOnStart();
        services.AddHostedService<ContentReportRetentionWorker>();
        services.AddHostedService<PromptLibraryWarmup>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => SuggestionsEndpoints.Map(endpoints);

    /// <summary>Prompt paketi açılışta yüklenir ve doğrulanır; bozuksa uygulama açılmaz.</summary>
    private sealed class PromptLibraryWarmup(IPromptLibrary library) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _ = library.Current;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
