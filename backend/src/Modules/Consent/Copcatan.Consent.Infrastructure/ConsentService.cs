using Copcatan.BuildingBlocks.Consent;
using Copcatan.Consent.Domain;
using Copcatan.Consent.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Copcatan.Consent.Infrastructure;

public sealed class ConsentOptions
{
    public const string SectionName = "Consent";

    /// <summary>Güncel aydınlatma/rıza metni sürümü; mobil <c>CAPTURE_CONSENT_VERSION</c> ile aynı olmalı. Metin değişince artırılır.</summary>
    public string RequiredVersion { get; set; } = "capture-2026-11";
}

/// <summary>Öneri için gerekli rıza türleri (§3, §8): üçü de güncel sürümle etkin olmalı.</summary>
public static class ConsentTypes
{
    public static readonly ConsentType[] Required = [ConsentType.ScreenCapture, ConsentType.AiProcessing, ConsentType.CrossBorderTransfer];

    public static string Wire(ConsentType type) => type switch
    {
        ConsentType.ScreenCapture => "screen_capture",
        ConsentType.AiProcessing => "ai_processing",
        _ => "cross_border_transfer",
    };

    public static ConsentType? Parse(string? value) => value switch
    {
        "screen_capture" => ConsentType.ScreenCapture,
        "ai_processing" => ConsentType.AiProcessing,
        "cross_border_transfer" => ConsentType.CrossBorderTransfer,
        _ => null,
    };
}

/// <summary>
/// Rıza kayıtları: verme yeni satır ekler, eski sürüm geri çekilmiş sayılır; geri çekme satırı silmez (ispat). Kapı
/// her öneri isteğinde tek indeksli sorgu yapar; geri çekme anında etkilidir.
/// </summary>
public sealed class ConsentService(ConsentDbContext db, IOptionsMonitor<ConsentOptions> options, TimeProvider time) : IConsentGate
{
    public string RequiredVersion => options.CurrentValue.RequiredVersion;

    public async Task<bool> HasRequiredConsentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var version = RequiredVersion;
        var active = await db.ConsentRecords.AsNoTracking()
            .Where(r => r.UserId == userId && r.WithdrawnAt == null && r.PolicyVersion == version)
            .Select(r => r.Type)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ConsentTypes.Required.All(active.Contains);
    }

    public Task<List<ConsentRecord>> ActiveAsync(Guid userId, CancellationToken cancellationToken) =>
        db.ConsentRecords.AsNoTracking().Where(r => r.UserId == userId && r.WithdrawnAt == null).OrderBy(r => r.GrantedAt).ToListAsync(cancellationToken);

    /// <summary>Aynı sürümle zaten etkin olan türler yeniden yazılmaz (idempotent).</summary>
    public async Task GrantAsync(Guid userId, IReadOnlyCollection<ConsentType> types, string version, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var active = await db.ConsentRecords.Where(r => r.UserId == userId && r.WithdrawnAt == null && types.Contains(r.Type))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var type in types)
        {
            if (active.Any(r => r.Type == type && r.PolicyVersion == version))
            {
                continue;
            }

            foreach (var old in active.Where(r => r.Type == type))
            {
                old.Withdraw(now);
            }

            db.ConsentRecords.Add(ConsentRecord.Grant(userId, type, version, now));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task WithdrawAsync(Guid userId, ConsentType type, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.ConsentRecords.Where(r => r.UserId == userId && r.Type == type && r.WithdrawnAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.WithdrawnAt, (DateTimeOffset?)now), cancellationToken);
    }
}
