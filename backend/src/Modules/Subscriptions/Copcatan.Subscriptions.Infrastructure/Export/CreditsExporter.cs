using Copcatan.BuildingBlocks.Accounts;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Endpoints;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Copcatan.Subscriptions.Infrastructure.Export;

public sealed record CreditsExport(
    int Balance,
    IReadOnlyList<CreditLedgerExport> Ledger,
    IReadOnlyList<CreditPurchaseExport> Purchases,
    IReadOnlyList<SubscriptionExport> Subscriptions);

public sealed record CreditLedgerExport(string Kind, int Delta, DateTimeOffset CreatedAt);

public sealed record CreditPurchaseExport(string ProductId, int Credits, string State, DateTimeOffset PurchasedAt, DateTimeOffset? ConsumedAt, DateTimeOffset? VoidedAt);

public sealed record SubscriptionExport(string ProductId, string BasePlanId, string State, bool IsTrialPhase, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt, bool AutoRenewing);

/// <summary>
/// Hak defteri (tüm hareketler), bakiye, paket satın almaları ve eski abonelik kayıtları (ADR-050). Satın alma
/// token'ı, token özeti, defter referansı (token özetinden türetilir) ve hesap/cihaz blind index'leri verilmez.
/// </summary>
internal sealed class CreditsExporter(SubscriptionsDbContext db) : IAccountDataExporter
{
    public string Section => "credits";

    public async Task<object> ExportAsync(Guid userId, CancellationToken cancellationToken)
    {
        var balance = await db.CreditBalances.AsNoTracking().Where(b => b.UserId == userId)
            .Select(b => (int?)b.Balance).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var ledger = await db.CreditLedger.AsNoTracking().Where(e => e.UserId == userId)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new { e.Kind, e.Delta, e.CreatedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var purchases = await db.CreditPurchases.AsNoTracking().Where(p => p.UserId == userId)
            .OrderBy(p => p.PurchasedAt)
            .Select(p => new { p.ProductId, p.Credits, p.State, p.PurchasedAt, p.ConsumedAt, p.VoidedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var subscriptions = await db.Subscriptions.AsNoTracking().Where(s => s.UserId == userId)
            .OrderBy(s => s.StartedAt)
            .Select(s => new { s.ProductId, s.BasePlanId, s.State, s.IsTrialPhase, s.StartedAt, s.ExpiresAt, s.AutoRenewing })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new CreditsExport(
            balance ?? 0,
            [.. ledger.Select(e => new CreditLedgerExport(e.Kind == CreditEntryKind.DeviceDebt ? "device_debt" : CreditsEndpoints.KindCode(e.Kind), e.Delta, e.CreatedAt))],
            [.. purchases.Select(p => new CreditPurchaseExport(p.ProductId, p.Credits, PurchaseState(p.State), p.PurchasedAt, p.ConsumedAt, p.VoidedAt))],
            [.. subscriptions.Select(s => new SubscriptionExport(s.ProductId, s.BasePlanId, SnakeCase(s.State.ToString()), s.IsTrialPhase, s.StartedAt, s.ExpiresAt, s.AutoRenewing))]);
    }

    private static string PurchaseState(CreditPurchaseState state) => state switch
    {
        CreditPurchaseState.Credited => "credited",
        CreditPurchaseState.Consumed => "consumed",
        CreditPurchaseState.Voided => "voided",
        _ => "other",
    };

    private static string SnakeCase(string value) =>
        string.Concat(value.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : string.Empty) + char.ToLowerInvariant(c) : c.ToString()));
}
