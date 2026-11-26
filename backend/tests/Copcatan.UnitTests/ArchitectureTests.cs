using System.Reflection;
using Copcatan.Api.Hosting;

namespace Copcatan.UnitTests;

/// <summary>Modül ve katman sınırları (ADR-004, ADR-009). Ek bağımlılık olmadan derleme referanslarıyla denetlenir.</summary>
public sealed class ArchitectureTests
{
    private static readonly string[] Modules = ["Identity", "Subscriptions", "Suggestions", "Usage", "Consent", "Platform"];

    public static TheoryData<string> ModuleNames => new(Modules);

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Domain_hicbir_cerceveye_ve_projeye_bagimli_degil(string module)
    {
        var references = ReferencesOf(module, "Domain");

        Assert.DoesNotContain(references, r =>
            r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            || r.StartsWith("Copcatan.", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Application_altyapiya_bagimli_degil(string module)
    {
        var references = ReferencesOf(module, "Application");

        Assert.DoesNotContain(references, r =>
            r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            || r == "Copcatan.BuildingBlocks"
            || r.EndsWith(".Infrastructure", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Modul_baska_modulun_katmanlarina_erismez(string module)
    {
        var others = Modules.Where(m => m != module).Select(m => $"Copcatan.{m}.").ToArray();

        foreach (var layer in new[] { "Domain", "Application", "Infrastructure" })
        {
            var references = ReferencesOf(module, layer);
            Assert.DoesNotContain(references, r => others.Any(o => r.StartsWith(o, StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void Tum_moduller_apiye_kayitli()
    {
        Assert.Equal(Modules.Order(), ModuleCatalog.All.Select(m => m.Name).Order());
    }

    private static List<string> ReferencesOf(string module, string layer) =>
        Assembly.Load($"Copcatan.{module}.{layer}").GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();
}
