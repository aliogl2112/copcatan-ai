using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Suggestions.Infrastructure.Persistence;

/// <summary>Kalıcı hesap silme: kullanıcının öneri geri bildirimleri ve bildirimleri silinir (ADR-047).</summary>
internal sealed class FeedbackEraser(SuggestionsDbContext db) : IAccountDataEraser
{
    public string ModuleName => "Suggestions";

    public async Task EraseAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.Feedback.Where(f => f.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await db.ContentReports.Where(r => r.UserId == userId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
