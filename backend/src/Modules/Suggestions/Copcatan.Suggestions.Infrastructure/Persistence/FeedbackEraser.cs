using Copcatan.BuildingBlocks.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Suggestions.Infrastructure.Persistence;

/// <summary>Kalıcı hesap silme: kullanıcının öneri geri bildirimleri silinir (ADR-047).</summary>
internal sealed class FeedbackEraser(SuggestionsDbContext db) : IAccountDataEraser
{
    public string ModuleName => "Suggestions";

    public Task EraseAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Feedback.Where(f => f.UserId == userId).ExecuteDeleteAsync(cancellationToken);
}
