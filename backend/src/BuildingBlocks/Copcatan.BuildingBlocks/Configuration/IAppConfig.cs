namespace Copcatan.BuildingBlocks.Configuration;

/// <summary>
/// Uzaktan yapılandırma okuma/yazma (AppConfig tablosu, ADR-015). Okumalar kısa süre önbelleklenir;
/// kill-switch gibi değerler en geç önbellek süresi kadar gecikmeyle yayılır.
/// </summary>
public interface IAppConfig
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken);

    Task SetAsync(string key, string value, CancellationToken cancellationToken);
}
