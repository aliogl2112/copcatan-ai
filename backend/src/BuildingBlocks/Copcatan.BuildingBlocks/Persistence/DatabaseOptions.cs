namespace Copcatan.BuildingBlocks.Persistence;

/// <summary>Veritabanı ayarları. Bağlantı dizesi <c>ConnectionStrings:Copcatan</c>, diğerleri <c>Database</c> bölümünden okunur.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const string ConnectionStringName = "Copcatan";

    /// <summary>Sır içerir: yalnızca ortam değişkeni veya Key Vault'tan gelir, repoda tutulmaz.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Geçici SQL hatalarında yeniden deneme sayısı (0 = kapalı).</summary>
    public int MaxRetryCount { get; set; } = 5;

    public int CommandTimeoutSeconds { get; set; } = 30;
}
