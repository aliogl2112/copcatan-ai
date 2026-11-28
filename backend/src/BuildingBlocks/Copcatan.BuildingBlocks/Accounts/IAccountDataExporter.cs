namespace Copcatan.BuildingBlocks.Accounts;

/// <summary>
/// Veri dışa aktarma (KVKK md. 11, GDPR md. 15/20; §8, ADR-050): her modül kullanıcının kendi tablolarındaki verisini
/// okunur biçimde verir; modüller birbirinin tablosuna dokunmaz (ADR-009). Sır, token, token özeti, blind index ve
/// şifreli ham bayt dışa aktarılmaz; şifreli alanlar çözülmüş metin olarak verilir. Dönen nesne JSON'a çevrilir.
/// </summary>
public interface IAccountDataExporter
{
    /// <summary>Dışa aktarma belgesindeki bölüm adı (snake_case, benzersiz), ör. <c>identity</c>.</summary>
    string Section { get; }

    Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken);
}
