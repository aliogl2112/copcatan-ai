using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Usage.Infrastructure.Persistence;

/// <summary>Kalıcı hesap silme: kullanım sayaçları ve (kullanılmayan) kota havuzu kayıtları silinir (ADR-047).</summary>
internal sealed class UsageEraser(UsageDbContext db) : IAccountDataEraser
{
    public string ModuleName => "Usage";

    public async Task EraseAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.UsageCounters.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.QuotaPools.Where(p => p.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
