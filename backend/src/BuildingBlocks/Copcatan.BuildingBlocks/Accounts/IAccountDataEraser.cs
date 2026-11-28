namespace Copcatan.BuildingBlocks.Accounts;

/// <summary>
/// Kalıcı hesap silmede (§8, ADR-047) her modül kendi verisini siler veya kimliksizleştirir; modüller birbirinin
/// tablosuna dokunmaz (ADR-009). İdempotent olmalı: yarıda kalan silme bir sonraki turda yeniden çalışır.
/// Silme işi bu arayüzün tüm kayıtlarını çağırdıktan sonra kullanıcı kaydını en son siler.
/// </summary>
public interface IAccountDataEraser
{
    /// <summary>Denetim ve hata günlüğü için modül adı.</summary>
    string ModuleName { get; }

    Task EraseAsync(Guid userId, CancellationToken cancellationToken);
}
