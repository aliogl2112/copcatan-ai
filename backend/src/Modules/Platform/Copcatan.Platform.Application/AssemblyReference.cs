using System.Reflection;

namespace Copcatan.Platform.Application;

/// <summary>Platform uygulama katmanı (use case'ler ilgili fazda eklenir). DI taraması ve mimari testleri için derleme işaretçisi.</summary>
public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
