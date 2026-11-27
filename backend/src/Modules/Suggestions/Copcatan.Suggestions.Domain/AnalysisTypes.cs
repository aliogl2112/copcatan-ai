namespace Copcatan.Suggestions.Domain;

/// <summary>Ekranın türü (§4.2 <c>detected_mode</c>).</summary>
public enum DetectedMode
{
    Image,
    Chat,
    Unsupported,
}

/// <summary>Öneri dili. Yeni dil = yeni stil paketi + ≥ 30 örnek + eval seti (§4.7).</summary>
public enum ReplyLanguage
{
    Tr,
    En,
}

/// <summary>Karşı tarafın kaba yaş aralığı; kişi tanınmaz, saklanmaz, yalnızca üslup için (§4.6).</summary>
public enum AgeBand
{
    Unknown,
    From18To24,
    From25To34,
    From35To44,
    From45,
    MinorSuspected,
}

public enum AgeSource
{
    Estimated,
    User,
}

public enum ConversationStage
{
    None,
    Icebreaker,
    WarmingUp,
    Flowing,
    Cooling,
    Planning,
}

public enum OtherPartySignal
{
    Unknown,
    Engaged,
    Neutral,
    Disinterested,

    /// <summary>Rahatsız ama toparlanabilir: flörtöz/cüretkar yok, yalnızca toparlama önerileri (§4.8).</summary>
    Uncomfortable,

    /// <summary>Kesin sınır (konuşmak istemiyor): hiç öneri yok, yalnızca uyarı (§4.8).</summary>
    Boundary,
}

/// <summary>Ton düzeltme düğmeleri (§4.7).</summary>
public enum RefineAction
{
    Regenerate,
    MoreFlirty,
    MoreDistant,
    MoreFriendly,
    MoreBold,
}

public static class AgeBands
{
    public const int AdultAge = 18;
    public const int MaxManualAge = 120;

    /// <summary>Kullanıcının elle girdiği yaştan aralık. 18 altı her zaman <see cref="AgeBand.MinorSuspected"/>.</summary>
    public static AgeBand FromAge(int age)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(age);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(age, MaxManualAge);
        return age switch
        {
            < AdultAge => AgeBand.MinorSuspected,
            <= 24 => AgeBand.From18To24,
            <= 34 => AgeBand.From25To34,
            <= 44 => AgeBand.From35To44,
            _ => AgeBand.From45,
        };
    }
}
