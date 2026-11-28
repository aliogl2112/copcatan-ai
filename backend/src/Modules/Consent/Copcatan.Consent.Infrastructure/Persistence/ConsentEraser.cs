using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Consent.Infrastructure.Persistence;

/// <summary>
/// Kalıcı hesap silme: rıza kayıtları ispat yükümlülüğü için silinmez, etkin olanlar geri çekilmiş sayılır. Kullanıcı
/// kaydı silinince kalan kayıt kimliksizdir (ADR-047; saklama süresi hukukçu onayına bağlı).
/// </summary>
internal sealed class ConsentEraser(ConsentDbContext db, TimeProvider time) : IAccountDataEraser
{
    public string ModuleName => "Consent";

    public Task EraseAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.ConsentRecords.Where(r => r.UserId == userId && r.WithdrawnAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.WithdrawnAt, (DateTimeOffset?)now), cancellationToken);
    }
}
