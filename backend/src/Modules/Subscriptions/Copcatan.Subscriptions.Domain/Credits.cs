namespace Copcatan.Subscriptions.Domain;

/// <summary>Hak defteri hareket türü (ADR-038). Defter yalnızca eklenir, kayıt değişmez.</summary>
public enum CreditEntryKind
{
    /// <summary>İlk giriş hoş geldin hakkı.</summary>
    Welcome = 1,

    /// <summary>Doğrulanmış paket satın alımı.</summary>
    Purchase = 2,

    /// <summary>Üretim için ayrılan hak (negatif).</summary>
    Consume = 3,

    /// <summary>Başarısız/öneri çıkmayan üretimin iadesi (pozitif).</summary>
    ConsumeReversal = 4,

    /// <summary>Play iadesi / voided satın alma (negatif).</summary>
    Void = 5,

    /// <summary>Kara listeli cihazda açılan yeni hesabın devraldığı cihaz borcu (negatif).</summary>
    DeviceDebt = 6,
}

/// <summary>
/// Değişmez hak hareketi. <c>(UserId, Kind, Reference)</c> tekildir: aynı satın alma, aynı istek veya aynı iade iki kez
/// işlenemez (idempotent). Bakiye = hareketlerin toplamı; <see cref="CreditBalance"/> aynı işlemde güncellenen özetidir.
/// </summary>
public sealed class CreditLedgerEntry
{
    public const int ReferenceMaxLength = 96;

    private CreditLedgerEntry()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public CreditEntryKind Kind { get; private set; }

    /// <summary>İşaretli miktar: kazanım pozitif, tüketim/void negatif.</summary>
    public int Delta { get; private set; }

    public string Reference { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static bool IsDebit(CreditEntryKind kind) => kind is CreditEntryKind.Consume or CreditEntryKind.Void or CreditEntryKind.DeviceDebt;

    public static CreditLedgerEntry Create(Guid userId, CreditEntryKind kind, int delta, string reference, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (reference.Length > ReferenceMaxLength)
        {
            throw new ArgumentException($"Referans en fazla {ReferenceMaxLength} karakter olabilir.", nameof(reference));
        }

        var expectedSign = IsDebit(kind) ? -1 : 1;
        if (delta == 0 || Math.Sign(delta) != expectedSign)
        {
            throw new ArgumentException("Hareket miktarı türüyle uyumsuz.", nameof(delta));
        }

        return new CreditLedgerEntry { Id = Guid.NewGuid(), UserId = userId, Kind = kind, Delta = delta, Reference = reference, CreatedAt = now };
    }
}

/// <summary>Kullanıcının güncel bakiyesi (defterin toplamı). Tüketim koşullu atomik <c>UPDATE</c> ile düşer; iade negatife indirebilir.</summary>
public sealed class CreditBalance
{
    private CreditBalance()
    {
    }

    public Guid UserId { get; private set; }

    public int Balance { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CreditBalance Open(Guid userId, DateTimeOffset now) => new() { UserId = userId, UpdatedAt = now };
}

/// <summary>Hoş geldin hakkı kaydı: Google hesabı ve cihaz blind index'i tekil (hesap silinip açılsa da tekrar verilmez).</summary>
public sealed class WelcomeGrant
{
    private WelcomeGrant()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public byte[] SubjectIndex { get; private set; } = [];

    public byte[] DeviceIndex { get; private set; } = [];

    public DateTimeOffset GrantedAt { get; private set; }

    public static WelcomeGrant Create(Guid userId, byte[] subjectIndex, byte[] deviceIndex, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), UserId = userId, SubjectIndex = subjectIndex, DeviceIndex = deviceIndex, GrantedAt = now,
    };
}

public enum CreditPurchaseState
{
    /// <summary>Defterde kredilendi, Play'de henüz consume edilmedi (arka plan işi tekrar dener).</summary>
    Credited = 1,

    Consumed = 2,

    /// <summary>Play iadesi / voided: defterde ters kayıt atıldı.</summary>
    Voided = 3,
}

/// <summary>
/// Doğrulanmış tüketilebilir paket satın alımı. Token SHA-256 özeti tekil (aynı token iki kez kredi vermez) ve şifreli kopyası
/// (consume için) tutulur; düz hâli saklanmaz, loglanmaz.
/// </summary>
public sealed class CreditPurchase
{
    private CreditPurchase()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string ProductId { get; private set; } = string.Empty;

    public byte[] PurchaseTokenHash { get; private set; } = [];

    public byte[] PurchaseTokenCiphertext { get; private set; } = [];

    public int PurchaseTokenKeyVersion { get; private set; }

    public int Credits { get; private set; }

    public CreditPurchaseState State { get; private set; }

    public DateTimeOffset PurchasedAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public DateTimeOffset? VoidedAt { get; private set; }

    public static CreditPurchase Credit(
        Guid userId, string productId, byte[] tokenHash, byte[] tokenCiphertext, int keyVersion, int credits, DateTimeOffset purchasedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(credits);
        if (tokenHash.Length != Subscription.HashLength || tokenCiphertext.Length is 0 or > Subscription.CiphertextMaxLength)
        {
            throw new ArgumentException("Token özeti veya şifreli kopyası geçersiz.", nameof(tokenHash));
        }

        return new CreditPurchase
        {
            Id = Guid.NewGuid(), UserId = userId, ProductId = productId, PurchaseTokenHash = tokenHash, PurchaseTokenCiphertext = tokenCiphertext,
            PurchaseTokenKeyVersion = keyVersion, Credits = credits, State = CreditPurchaseState.Credited, PurchasedAt = purchasedAt,
        };
    }

    public void MarkConsumed(DateTimeOffset now)
    {
        if (State == CreditPurchaseState.Credited)
        {
            State = CreditPurchaseState.Consumed;
            ConsumedAt = now;
        }
    }

    /// <summary><c>true</c>: ilk kez voided oldu (defterde ters kayıt gerekir).</summary>
    public bool MarkVoided(DateTimeOffset now)
    {
        if (State == CreditPurchaseState.Voided)
        {
            return false;
        }

        State = CreditPurchaseState.Voided;
        VoidedAt = now;
        return true;
    }
}

/// <summary>Hak hesabının Google hesabı blind index'i (kara liste için; düz <c>sub</c> bu modülde tutulmaz).</summary>
public sealed class CreditAccount
{
    private CreditAccount()
    {
    }

    public Guid UserId { get; private set; }

    public byte[] SubjectIndex { get; private set; } = [];

    public static CreditAccount Create(Guid userId, byte[] subjectIndex) => new() { UserId = userId, SubjectIndex = subjectIndex };
}

/// <summary>Hesabın giriş yaptığı cihazlar (Android ID blind index); iade olunca hepsi kara listeye girer.</summary>
public sealed class CreditDeviceLink
{
    private CreditDeviceLink()
    {
    }

    public Guid UserId { get; private set; }

    public byte[] DeviceIndex { get; private set; } = [];

    public DateTimeOffset LinkedAt { get; private set; }

    public static CreditDeviceLink Create(Guid userId, byte[] deviceIndex, DateTimeOffset now) => new() { UserId = userId, DeviceIndex = deviceIndex, LinkedAt = now };
}

public enum CreditBlockKind
{
    Device = 1,
    Account = 2,
}

/// <summary>
/// İade kara listesi (ADR-038): cihaz veya Google hesabı. <see cref="Debt"/> karşılığı ödenmemiş hak (birikimli); kara listeli
/// cihazda açılan yeni hesap hoş geldin hakkı almaz ve bu borçla başlar. Yalnızca yönetici komutuyla kaldırılır.
/// </summary>
public sealed class CreditBlock
{
    private CreditBlock()
    {
    }

    public byte[] Index { get; private set; } = [];

    public CreditBlockKind Kind { get; private set; }

    public int Debt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CreditBlock Create(byte[] index, CreditBlockKind kind, int debt, DateTimeOffset now) =>
        new() { Index = index, Kind = kind, Debt = Math.Max(0, debt), UpdatedAt = now };

    /// <summary>Borç büyüdüyse günceller (küçülmez: ödenmemiş toplam).</summary>
    public void Raise(int debt, DateTimeOffset now)
    {
        if (debt > Debt)
        {
            Debt = debt;
            UpdatedAt = now;
        }
    }
}
