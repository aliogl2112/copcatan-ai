using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Consent.Infrastructure.Persistence;

public sealed record ConsentExport(string Type, string Version, DateTimeOffset GrantedAt, DateTimeOffset? WithdrawnAt);

/// <summary>Verilmiş ve geri çekilmiş tüm rıza kayıtları, sürümüyle (ADR-048, ADR-050).</summary>
internal sealed class ConsentExporter(ConsentDbContext db) : IAccountDataExporter
{
    public string Section => "consents";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var records = await db.ConsentRecords.AsNoTracking().Where(r => r.UserId == userId)
            .OrderBy(r => r.GrantedAt)
            .Select(r => new { r.Type, r.PolicyVersion, r.GrantedAt, r.WithdrawnAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return records.Select(r => new ConsentExport(ConsentTypes.Wire(r.Type), r.PolicyVersion, r.GrantedAt, r.WithdrawnAt)).ToList();
    }
}
