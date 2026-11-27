namespace Copcatan.BuildingBlocks.Consent;

/// <summary>
/// KVKK açık rıza kapısı (§8, ADR-048): öneri uçları ekran yakalama, yapay zekâ işleme ve yurt dışı aktarım rızalarının
/// güncel sürümle etkin olmasını ister. Uygulama: Consent modülü.
/// </summary>
public interface IConsentGate
{
    Task<bool> HasRequiredConsentsAsync(Guid userId, CancellationToken cancellationToken);
}

public static class ConsentErrors
{
    /// <summary>Gerekli rızalardan biri yok, geri çekilmiş veya eski sürüm: istemci rıza ekranını gösterir.</summary>
    public const string Required = "consent_required";

    public const string InvalidRequest = "invalid_request";

    /// <summary>İstemcinin onayladığı metin sürümü güncel değil.</summary>
    public const string VersionMismatch = "consent_version_mismatch";
}
