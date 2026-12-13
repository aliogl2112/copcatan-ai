using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Copcatan.BuildingBlocks.Credits;

/// <summary>
/// Mesaj hakkı ayırma sonucu (ADR-038). Hak üretimden önce ayrılır; üretim başarısızsa veya öneri çıkmazsa
/// <see cref="ICreditWallet.RefundAsync"/> ile iade edilir (kullanıcı başarısız üretim için ödemez).
/// </summary>
public sealed record CreditReservation(bool Allowed, Guid UserId, int Cost, string Reference, int Balance)
{
    /// <summary>Ücretsiz işlem (ör. ilk ton düzeltmeleri) veya yerel <see cref="CreditMode.Free"/>: defterde hareket yok.</summary>
    public static CreditReservation Free(Guid userId, int balance = 0) => new(true, userId, 0, string.Empty, balance);
}

/// <summary>Sunucu tarafı hak cüzdanı; bakiye değişmez hareket defterinden (istemciye güvenilmez). Uygulama: Subscriptions modülü.</summary>
public interface ICreditWallet
{
    /// <summary>Bakiye yeterliyse <paramref name="cost"/> hakkı atomik düşer. <paramref name="reference"/> istek başına tekildir (idempotent).</summary>
    Task<CreditReservation> TryReserveAsync(Guid userId, int cost, string reference, CancellationToken cancellationToken);

    Task RefundAsync(CreditReservation reservation, CancellationToken cancellationToken);

    Task<int> GetBalanceAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Her başarılı girişte: hesabı ve cihazı (Android ID) bağlar; kara listede değilse ilk girişte hoş geldin hakkı (Google hesabı
    /// ve cihaz başına bir kez), kara listeli cihazda açılan yeni hesaba cihaz borcu. İdempotent. <paramref name="hasDeviceSignal"/> false ise
    /// (istemci Android ID göndermedi, yalnızca kurulum kimliği var) hoş geldin hakkı verilmez: kurulum kimliği yeniden kurulumda değişir ve
    /// cihaz başına tek hak kuralı (ADR-061) aşılabilirdi.
    /// </summary>
    Task OnSignInAsync(Guid userId, bool isNewUser, string googleSubject, string deviceSignal, bool hasDeviceSignal, CancellationToken cancellationToken);

    /// <summary>Günlük üretim sınırı: son satın alımdan sonraki iade penceresinde (48 sa) sınırlı, sonra yok (<c>null</c>).</summary>
    Task<int?> DailyLimitAsync(Guid userId, CancellationToken cancellationToken);
}

public enum CreditMode
{
    /// <summary>Hak defteri zorunlu. Production'da tek geçerli değer.</summary>
    Enforce = 1,

    /// <summary>Yalnızca yerel geliştirme: hak düşmez (öneri akışı Play hesabı olmadan denenebilir).</summary>
    Free = 2,
}

public sealed class CreditModeOptions
{
    public const string SectionName = "Credits";

    public CreditMode Mode { get; set; } = CreditMode.Enforce;
}

/// <summary>Uçların kullandığı kapı: kip + cüzdan. Singleton; cüzdan kendi kapsamını açar.</summary>
public sealed class CreditGate(ICreditWallet wallet, IOptionsMonitor<CreditModeOptions> options)
{
    public const string InsufficientCode = "insufficient_credits";

    public bool IsFree => options.CurrentValue.Mode == CreditMode.Free;

    public Task<CreditReservation> TryReserveAsync(Guid userId, int cost, string reference, CancellationToken cancellationToken) =>
        IsFree || cost <= 0
            ? Task.FromResult(CreditReservation.Free(userId))
            : wallet.TryReserveAsync(userId, cost, reference, cancellationToken);

    public Task RefundAsync(CreditReservation reservation, CancellationToken cancellationToken) =>
        reservation.Cost > 0 ? wallet.RefundAsync(reservation, cancellationToken) : Task.CompletedTask;

    /// <summary>Günlük sınır: yerel Free kipte yok; aksi hâlde yalnızca iade penceresinde (ADR-038).</summary>
    public Task<int?> DailyLimitAsync(Guid userId, CancellationToken cancellationToken) =>
        IsFree ? Task.FromResult<int?>(null) : wallet.DailyLimitAsync(userId, cancellationToken);
}

public static class CreditSetup
{
    public static IServiceCollection AddCopcatanCredits(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var isProduction = environment.IsProduction();
        services.AddOptions<CreditModeOptions>()
            .Bind(configuration.GetSection(CreditModeOptions.SectionName))
            .Validate(o => !isProduction || o.Mode == CreditMode.Enforce, "Credits:Mode üretimde Enforce olmalı.")
            .ValidateOnStart();
        services.AddSingleton<CreditGate>();
        return services;
    }
}

/// <summary>Hak maliyetleri (yapılandırmadan, ADR-038). Uygulama: Subscriptions modülü.</summary>
public interface ICreditPricing
{
    int AnalyzeCost { get; }

    /// <summary>Bu analizde şimdiye kadar yapılmış ton düzeltme sayısına göre bir sonrakinin hakkı (ilk N ücretsiz).</summary>
    int RefineCost(int refinesUsed);

    /// <summary>Ekran sayısına göre profil analizi hakkı; izin verilen üst sınırı aşarsa <c>null</c>.</summary>
    int? ProfileCost(int screens);

    /// <summary>Hak kademelerinin izin verdiği en fazla profil ekranı.</summary>
    int MaxProfileScreens { get; }
}
