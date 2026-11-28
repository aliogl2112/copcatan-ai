using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Usage.Infrastructure.Persistence;

public sealed record UsageExport(IReadOnlyList<UsageDayExport> Daily, IReadOnlyList<QuotaPoolExport> QuotaPools);

public sealed record UsageDayExport(DateOnly Day, int AnalysisCount);

public sealed record QuotaPoolExport(string PoolId, int UsedUnits, DateTimeOffset EndsAt);

/// <summary>Günlük analiz sayaçları ve (eski abonelik) kota havuzları (ADR-050).</summary>
internal sealed class UsageExporter(UsageDbContext db) : IAccountDataExporter
{
    public string Section => "usage";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var daily = await db.UsageCounters.AsNoTracking().Where(c => c.UserId == userId)
            .OrderBy(c => c.Day)
            .Select(c => new UsageDayExport(c.Day, c.AnalysisCount))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var pools = await db.QuotaPools.AsNoTracking().Where(p => p.UserId == userId)
            .OrderBy(p => p.EndsAt)
            .Select(p => new QuotaPoolExport(p.PoolId, p.UsedUnits, p.EndsAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new UsageExport(daily, pools);
    }
}
