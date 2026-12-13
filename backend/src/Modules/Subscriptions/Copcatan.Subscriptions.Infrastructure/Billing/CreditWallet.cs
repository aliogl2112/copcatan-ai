using Copcatan.BuildingBlocks.Credits;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>
/// Hak defteri (ADR-038). Her hareket defter kaydı + bakiye güncellemesi olarak tek transaction'da yazılır; defter
/// <c>(UserId, Kind, Reference)</c> tekil olduğundan aynı hareket iki kez uygulanmaz. Tüketim koşullu atomik
/// <c>UPDATE ... WHERE Balance &gt;= cost</c> ile yapılır: eşzamanlı isteklerde bakiye negatife düşmez.
/// Singleton'dır; her çağrı kendi kapsamında DbContext açar.
/// </summary>
internal sealed partial class CreditWallet(
    IServiceScopeFactory scopes, IFieldEncryptor encryptor, IOptionsMonitor<CreditOptions> options, TimeProvider time, ILogger<CreditWallet> logger)
    : ICreditWallet
{
    /// <summary>Blind index amaçları: Google hesabı ve cihaz (Android ID). Hoş geldin hakkı ve kara liste aynı özeti kullanır.</summary>
    internal const string SubjectPurpose = "credits.subject";
    internal const string DevicePurpose = "credits.device";

    public async Task<CreditReservation> TryReserveAsync(Guid userId, int cost, string reference, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cost);
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            var now = time.GetUtcNow();
            var reserved = await db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
            {
                db.ChangeTracker.Clear();
                var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                await using (tx.ConfigureAwait(false))
                {
                    var updated = await db.CreditBalances
                        .Where(b => b.UserId == userId && b.Balance >= cost)
                        .ExecuteUpdateAsync(s => s.SetProperty(b => b.Balance, b => b.Balance - cost).SetProperty(b => b.UpdatedAt, now), ct)
                        .ConfigureAwait(false);
                    if (updated == 0)
                    {
                        await tx.RollbackAsync(ct).ConfigureAwait(false);
                        return false;
                    }

                    db.CreditLedger.Add(CreditLedgerEntry.Create(userId, CreditEntryKind.Consume, -cost, reference, now));
                    await db.SaveChangesAsync(ct).ConfigureAwait(false);
                    await tx.CommitAsync(ct).ConfigureAwait(false);
                    return true;
                }
            }, cancellationToken).ConfigureAwait(false);

            var balance = await BalanceAsync(db, userId, cancellationToken).ConfigureAwait(false);
            return new CreditReservation(reserved, userId, reserved ? cost : 0, reference, balance);
        }
    }

    public async Task RefundAsync(CreditReservation reservation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (!reservation.Allowed || reservation.Cost <= 0)
        {
            return;
        }

        await ApplyAsync(reservation.UserId, CreditEntryKind.ConsumeReversal, reservation.Cost, reservation.Reference, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> GetBalanceAsync(Guid userId, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await BalanceAsync(scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>(), userId, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task OnSignInAsync(Guid userId, bool isNewUser, string googleSubject, string deviceSignal, bool hasDeviceSignal, CancellationToken cancellationToken)
    {
        var subjectIndex = encryptor.BlindIndex(googleSubject, SubjectPurpose);
        var deviceIndex = encryptor.BlindIndex(deviceSignal, DevicePurpose);
        var now = time.GetUtcNow();
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            await LinkAsync(db, userId, subjectIndex, deviceIndex, now, cancellationToken).ConfigureAwait(false);

            var blocks = await db.CreditBlocks.AsNoTracking()
                .Where(b => b.Index == subjectIndex || b.Index == deviceIndex)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            if (blocks.Count > 0)
            {
                // Kara liste: hoş geldin hakkı yok; kara listeli cihazda açılan yeni hesap cihazın borcuyla başlar.
                var debt = blocks.Max(b => b.Debt);
                if (isNewUser && debt > 0)
                {
                    await ApplyAsync(userId, CreditEntryKind.DeviceDebt, debt, $"debt:{Convert.ToHexStringLower(deviceIndex)}", cancellationToken)
                        .ConfigureAwait(false);
                }

                return;
            }

            // Cihaz başına tek hoş geldin hakkı (ADR-061): Android ID yoksa kurulum kimliğine güvenilmez, hak verilmez.
            var amount = options.CurrentValue.WelcomeCredits;
            if (amount <= 0 || !hasDeviceSignal || await db.WelcomeGrants.AsNoTracking()
                    .AnyAsync(g => g.SubjectIndex == subjectIndex || g.DeviceIndex == deviceIndex, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                await db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
                {
                    db.ChangeTracker.Clear();
                    var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                    await using (tx.ConfigureAwait(false))
                    {
                        db.WelcomeGrants.Add(WelcomeGrant.Create(userId, subjectIndex, deviceIndex, now));
                        db.CreditLedger.Add(CreditLedgerEntry.Create(userId, CreditEntryKind.Welcome, amount, "welcome", now));
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                        await AddToBalanceAsync(db, userId, amount, now, ct).ConfigureAwait(false);
                        await tx.CommitAsync(ct).ConfigureAwait(false);
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException)
            {
                // Eşzamanlı giriş aynı hesap/cihaz için hakkı zaten verdi.
                LogWelcomeRace(logger);
            }
        }
    }

    public async Task<int?> DailyLimitAsync(Guid userId, CancellationToken cancellationToken)
    {
        var window = options.CurrentValue.RefundWindow;
        var since = time.GetUtcNow() - TimeSpan.FromHours(window.Hours);
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            var recent = await db.CreditPurchases.AsNoTracking()
                .AnyAsync(p => p.UserId == userId && p.PurchasedAt > since && p.State != CreditPurchaseState.Voided, cancellationToken)
                .ConfigureAwait(false);
            return recent ? window.DailyLimit : null;
        }
    }

    /// <summary>
    /// İade sonrası (ADR-038): bakiye negatifse ödenmemiş miktar borç olarak hesabın Google hesabı ve giriş yaptığı tüm cihazlar
    /// kara listeye yazılır (borç birikimli, küçülmez). Yalnızca yönetici komutuyla kaldırılır.
    /// </summary>
    internal async Task BlockAfterVoidAsync(Guid userId, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            var debt = -await BalanceAsync(db, userId, cancellationToken).ConfigureAwait(false);
            if (debt <= 0)
            {
                return;
            }

            var now = time.GetUtcNow();
            var subjects = await db.CreditAccounts.AsNoTracking().Where(a => a.UserId == userId).Select(a => a.SubjectIndex)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var devices = await db.CreditDeviceLinks.AsNoTracking().Where(d => d.UserId == userId).Select(d => d.DeviceIndex)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var targets = subjects.Select(s => (Index: s, Kind: CreditBlockKind.Account))
                .Concat(devices.Select(d => (Index: d, Kind: CreditBlockKind.Device)));
            foreach (var (index, kind) in targets)
            {
                var block = await db.CreditBlocks.FirstOrDefaultAsync(b => b.Index == index, cancellationToken).ConfigureAwait(false);
                if (block is null)
                {
                    db.CreditBlocks.Add(CreditBlock.Create(index, kind, debt, now));
                }
                else
                {
                    block.Raise(debt, now);
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            LogBlocked(logger, devices.Count, debt);
        }
    }

    private static async Task LinkAsync(
        SubscriptionsDbContext db, Guid userId, byte[] subjectIndex, byte[] deviceIndex, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await db.CreditAccounts.AnyAsync(a => a.UserId == userId, cancellationToken).ConfigureAwait(false))
        {
            db.CreditAccounts.Add(CreditAccount.Create(userId, subjectIndex));
        }

        if (!await db.CreditDeviceLinks.AnyAsync(d => d.UserId == userId && d.DeviceIndex == deviceIndex, cancellationToken).ConfigureAwait(false))
        {
            db.CreditDeviceLinks.Add(CreditDeviceLink.Create(userId, deviceIndex, now));
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Eşzamanlı giriş bağlantıyı zaten yazdı.
        }

        db.ChangeTracker.Clear();
    }

    /// <summary>Defter kaydı + bakiye. Aynı (kullanıcı, tür, referans) daha önce uygulandıysa <c>false</c> (idempotent).</summary>
    internal async Task<bool> ApplyAsync(Guid userId, CreditEntryKind kind, int amount, string reference, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var delta = CreditLedgerEntry.IsDebit(kind) ? -amount : amount;
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
            var now = time.GetUtcNow();
            try
            {
                await db.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
                {
                    db.ChangeTracker.Clear();
                    var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
                    await using (tx.ConfigureAwait(false))
                    {
                        db.CreditLedger.Add(CreditLedgerEntry.Create(userId, kind, delta, reference, now));
                        await db.SaveChangesAsync(ct).ConfigureAwait(false);
                        await AddToBalanceAsync(db, userId, delta, now, ct).ConfigureAwait(false);
                        await tx.CommitAsync(ct).ConfigureAwait(false);
                    }
                }, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (DbUpdateException)
            {
                if (await ExistsAsync(db, userId, kind, reference, cancellationToken).ConfigureAwait(false))
                {
                    return false;
                }

                throw;
            }
        }
    }

    internal static Task<int> BalanceAsync(SubscriptionsDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.CreditBalances.AsNoTracking().Where(b => b.UserId == userId).Select(b => b.Balance).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Parametreli upsert (satır kilidiyle): satır yoksa açar, varsa ekler. Negatif miktar bakiyeyi negatife indirebilir (iade).</summary>
    private static Task<int> AddToBalanceAsync(SubscriptionsDbContext db, Guid userId, int delta, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE subscriptions.CreditBalances WITH (UPDLOCK, SERIALIZABLE) SET Balance = Balance + {delta}, UpdatedAt = {now} WHERE UserId = {userId};
            IF @@ROWCOUNT = 0 INSERT INTO subscriptions.CreditBalances (UserId, Balance, UpdatedAt) VALUES ({userId}, {delta}, {now});
            """,
            cancellationToken);

    private static Task<bool> ExistsAsync(SubscriptionsDbContext db, Guid userId, CreditEntryKind kind, string reference, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        return db.CreditLedger.AsNoTracking().AnyAsync(e => e.UserId == userId && e.Kind == kind && e.Reference == reference, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "İade sonrası kara liste: {Devices} cihaz ve hesap, borç {Debt} hak")]
    private static partial void LogBlocked(ILogger logger, int devices, int debt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hoş geldin hakkı eşzamanlı istekte zaten verildi")]
    private static partial void LogWelcomeRace(ILogger logger);
}
