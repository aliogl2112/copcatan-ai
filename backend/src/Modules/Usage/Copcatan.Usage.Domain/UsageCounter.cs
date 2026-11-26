namespace Copcatan.Usage.Domain;

/// <summary>Kullanıcının UTC gün bazında analiz sayacı (adil kullanım limiti, §5). Eşzamanlılık <c>rowversion</c> ile.</summary>
public sealed class UsageCounter
{
    private UsageCounter()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>UTC takvim günü.</summary>
    public DateOnly Day { get; private set; }

    public int AnalysisCount { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static UsageCounter Start(Guid userId, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new UsageCounter
        {
            UserId = userId,
            Day = DateOnly.FromDateTime(now.UtcDateTime),
            UpdatedAt = now,
        };
    }

    public bool HasReached(int dailyLimit) => AnalysisCount >= dailyLimit;

    /// <summary>Limit dolmadıysa sayacı artırır; dolmuşsa <c>false</c>.</summary>
    public bool TryIncrement(int dailyLimit, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dailyLimit);
        if (HasReached(dailyLimit))
        {
            return false;
        }

        AnalysisCount++;
        UpdatedAt = now;
        return true;
    }
}
