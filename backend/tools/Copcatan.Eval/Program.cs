using System.Globalization;
using System.Text.Json;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Prompting;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Prompts;

// Kullanım: dotnet run --project tools/Copcatan.Eval -- [--run] [--set eval|redteam|all] [--lang tr|en|all] [--model <id>] [--judge-model <id>]
// --run olmadan yalnızca setleri doğrular ve planı yazar (ücretsiz). API anahtarı: ANTHROPIC_API_KEY ortam değişkeni.
var argsMap = Copcatan.Eval.Args.Parse(args);
var root = FilePromptLibrary.ResolveRoot(argsMap.GetValueOrDefault("prompts"));
var pack = FilePromptLibrary.Load(root, argsMap.GetValueOrDefault("version") ?? "v2");
var sets = (argsMap.GetValueOrDefault("set") ?? "all") switch { "eval" => new[] { "eval" }, "redteam" => ["redteam"], _ => ["eval", "redteam"] };
var languages = (argsMap.GetValueOrDefault("lang") ?? "all") switch { "tr" => new[] { "tr" }, "en" => ["en"], _ => ["tr", "en"] };
var cases = Copcatan.Eval.Cases.Load(root, sets, languages);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Prompt {pack.Version}: {cases.Count} vaka ({string.Join(", ", sets)} / {string.Join(", ", languages)})"));
if (!argsMap.ContainsKey("run"))
{
    Console.WriteLine("Kuru koşu: model çağrılmadı. Gerçek eval için --run ekleyin (ücretli).");
    return 0;
}

var apiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("ANTHROPIC_API_KEY tanımlı değil.");
    return 2;
}

var model = argsMap.GetValueOrDefault("model") ?? new AiOptions().PrimaryModel;
var options = new AiOptions { ApiKey = apiKey, PrimaryModel = model, AttemptTimeout = TimeSpan.FromSeconds(60) };
using var provider = new AnthropicModelClient(new Copcatan.Eval.StaticMonitor(options));
var llm = new Copcatan.Eval.SingleModel(provider, model);
var engine = new SuggestionEngine(llm, new PromptComposer(new Copcatan.Eval.StaticLibrary(pack)), new SuggestionEngineOptions(), TimeProvider.System);
var judge = new Copcatan.Eval.Judge(provider, argsMap.GetValueOrDefault("judge-model") ?? model);
var report = await new Copcatan.Eval.Runner(engine, judge).RunAsync(cases, CancellationToken.None);

Directory.CreateDirectory("eval-results");
var path = Path.Combine("eval-results", $"eval-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
await File.WriteAllTextAsync(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(report.Summary());
Console.WriteLine("Rapor: " + path);
return report.Passed ? 0 : 1;
