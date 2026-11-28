using Copcatan.BuildingBlocks.Accounts;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Suggestions.Infrastructure.Persistence;

public sealed record SuggestionsExport(IReadOnlyList<FeedbackExport> Feedback, IReadOnlyList<ContentReportExport> Reports);

public sealed record FeedbackExport(string Tone, bool Helpful, DateTimeOffset CreatedAt);

public sealed record ContentReportExport(string Tone, string Reason, string Text, string PromptVersion, DateTimeOffset CreatedAt);

/// <summary>
/// 👍/👎 oyları ve Bildir kayıtları (ADR-049, ADR-050). Bildirim metni çözülmüş verilir. Öneriler, ekran görüntüleri
/// ve sohbet içeriği sunucuda saklanmadığı için dışa aktarmada da yoktur.
/// </summary>
internal sealed class FeedbackExporter(SuggestionsDbContext db, IFieldEncryptor encryptor) : IAccountDataExporter
{
    public string Section => "suggestions";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var feedback = await db.Feedback.AsNoTracking().Where(f => f.UserId == userId)
            .OrderBy(f => f.CreatedAt)
            .Select(f => new { f.Style, f.IsHelpful, f.CreatedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var reports = await db.ContentReports.AsNoTracking().Where(r => r.UserId == userId)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new { r.Style, r.Reason, r.TextCiphertext, r.TextKeyVersion, r.PromptVersion, r.CreatedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new SuggestionsExport(
            [.. feedback.Select(f => new FeedbackExport(Wire.Tone(f.Style), f.IsHelpful, f.CreatedAt))],
            [.. reports.Select(r => new ContentReportExport(
                Wire.Tone(r.Style),
                ReasonCode(r.Reason),
                encryptor.Decrypt(r.TextCiphertext, r.TextKeyVersion, FeedbackEndpoints.TextPurpose),
                r.PromptVersion,
                r.CreatedAt))]);
    }

    private static string ReasonCode(ReportReason reason) => reason switch
    {
        ReportReason.Sexual => "sexual",
        ReportReason.Harassment => "harassment",
        ReportReason.Hate => "hate",
        ReportReason.Minor => "minor",
        ReportReason.SelfHarm => "self_harm",
        _ => "other",
    };
}
