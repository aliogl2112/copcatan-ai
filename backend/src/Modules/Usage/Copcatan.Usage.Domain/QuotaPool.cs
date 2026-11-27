namespace Copcatan.Usage.Domain;

/// <summary>
/// KULLANILMIYOR (ADR-038: plan havuzu kalktı). Tablo silme migration'ı kullanıcı onayı bekliyor; o zamana kadar eşleme durur.
/// Planın faturalama dönemi havuzu (ADR-035). Kimlik abonelik + dönem başlangıcından türetilir; limit kayıtta değil,
/// her ayırmada yapılandırmadan okunur (kota değişikliği hemen uygulanır). Artış koşullu atomik <c>UPDATE</c> ile yapılır.
/// </summary>
public sealed class QuotaPool
{
    public const int PoolIdMaxLength = 96;

    private QuotaPool()
    {
    }

    public string PoolId { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    /// <summary>Kullanılan birim (analiz = RefinesPerAnalysis birim, ton düzeltme = 1).</summary>
    public int UsedUnits { get; private set; }

    /// <summary>Dönem sonu; süresi geçmiş havuzlar temizlenebilir.</summary>
    public DateTimeOffset EndsAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static QuotaPool Open(string poolId, Guid userId, DateTimeOffset endsAt, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poolId);
        if (poolId.Length > PoolIdMaxLength)
        {
            throw new ArgumentException($"Havuz kimliği en fazla {PoolIdMaxLength} karakter olabilir.", nameof(poolId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new QuotaPool { PoolId = poolId, UserId = userId, EndsAt = endsAt, UpdatedAt = now };
    }
}
