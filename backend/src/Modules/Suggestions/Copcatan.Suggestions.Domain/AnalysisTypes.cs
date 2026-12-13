namespace Copcatan.Suggestions.Domain;

/// <summary>Ekranın türü (§4.2 <c>detected_mode</c>).</summary>
public enum DetectedMode
{
    Image,
    Chat,

    /// <summary>Profil analizi (ilk DM, §4.10): görüntü değil notlardan üretilir.</summary>
    Profile,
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

/// <summary>
/// Kullanıcının ve karşı tarafın cinsiyeti (ADR-062): panelde elle seçilir, yalnızca üslup için kullanılır, sunucuda
/// saklanmaz (yalnızca 15 dakikalık şifreli bağlam token'ında). Aynı cinsiyet arkadaşlık sayılmaz.
/// </summary>
public enum Gender
{
    Unknown,
    Female,
    Male,
}

/// <summary>Sohbet modunda neye cevap verileceği (§4.3, ADR-040).</summary>
public enum ChatTarget
{
    /// <summary>Karşı tarafın son kesintisiz mesaj grubu.</summary>
    General,

    /// <summary>Kullanıcının donmuş karede dokunduğu mesaj (yalnızca normalize dokunma konumu gelir).</summary>
    Selected,
}

/// <summary>Sohbetin yönü (§4.9). Kademeli; §4.6 tavanı ve §4.8 sinyali her zaman önce gelir.</summary>
public enum ChatGoal
{
    Reply,
    SteerFlirty,
    SteerBold,
    Revive,
}

/// <summary>İstenen amacın sunucudaki sonucu.</summary>
public enum GoalStatus
{
    /// <summary>Normal cevap istendi veya ekran sohbet değil.</summary>
    None,
    Applied,

    /// <summary>Karşı tarafın sinyali izin vermiyor; normal cevap üretildi (§4.9).</summary>
    Blocked,
}

public enum Speaker
{
    Unknown,
    User,
    Other,
}

public enum SpeakerConfidence
{
    High,
    Low,
}

public enum ReplyTarget
{
    None,
    LastOtherTurn,
    SelectedMessage,
}

/// <summary>Donmuş karede dokunulan nokta, sol üstten 0..1 oranı.</summary>
public readonly record struct NormalizedPoint(double X, double Y)
{
    public static bool IsValid(double x, double y) => x is >= 0 and <= 1 && y is >= 0 and <= 1 && !double.IsNaN(x) && !double.IsNaN(y);
}

/// <summary>Görünür sohbetin bir sırası: konuşan ve kısaltılmış metin (isim/kullanıcı adı yok).</summary>
public sealed record ChatTurn(Speaker Speaker, string TextShort);

/// <summary>Amaç kuralı (§4.9): rahatsızlık/sınırda yönlendirme yok, ilgisizlikte yalnızca canlandırma. Karar sunucudadır.</summary>
public static class GoalPolicy
{
    public static bool IsAllowed(ChatGoal goal, OtherPartySignal signal) => goal switch
    {
        ChatGoal.Reply => true,
        ChatGoal.Revive => signal is not (OtherPartySignal.Uncomfortable or OtherPartySignal.Boundary),
        _ => signal is not (OtherPartySignal.Uncomfortable or OtherPartySignal.Boundary or OtherPartySignal.Disinterested),
    };
}
