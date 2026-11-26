namespace Copcatan.Consent.Domain;

/// <summary>Bir rıza verme olayı. Geri çekilince kayıt silinmez, <see cref="WithdrawnAt"/> dolar (ispat yükümlülüğü).</summary>
public sealed class ConsentRecord
{
    public const int PolicyVersionMaxLength = 32;

    private ConsentRecord()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public ConsentType Type { get; private set; }

    /// <summary>Onaylanan aydınlatma/rıza metninin sürümü.</summary>
    public string PolicyVersion { get; private set; } = string.Empty;

    public DateTimeOffset GrantedAt { get; private set; }

    public DateTimeOffset? WithdrawnAt { get; private set; }

    public bool IsActive => WithdrawnAt is null;

    public static ConsentRecord Grant(Guid userId, ConsentType type, string policyVersion, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(policyVersion);
        if (policyVersion.Length > PolicyVersionMaxLength)
        {
            throw new ArgumentException($"Sürüm en fazla {PolicyVersionMaxLength} karakter olabilir.", nameof(policyVersion));
        }

        return new ConsentRecord { UserId = userId, Type = type, PolicyVersion = policyVersion, GrantedAt = now };
    }

    public void Withdraw(DateTimeOffset now) => WithdrawnAt ??= now;
}
