using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.BuildingBlocks;

/// <summary>Bir modülün API'ye kendini kaydettiği sözleşme (ADR-004).</summary>
public interface IModule
{
    /// <summary>Modül adı (ör. "Identity").</summary>
    string Name { get; }

    /// <summary>Modülün servislerini ve veritabanı bağlamını kaydeder.</summary>
    void Register(IServiceCollection services, IConfiguration configuration);

    /// <summary>Modülün HTTP uçlarını ekler. Uçlar varsayılan olarak girişli kullanıcı ister (fallback politika).</summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
    }
}
