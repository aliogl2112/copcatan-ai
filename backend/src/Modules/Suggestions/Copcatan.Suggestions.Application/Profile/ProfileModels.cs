using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;

namespace Copcatan.Suggestions.Application.Profile;

/// <summary>Notun kaynağı (§4.10): kişinin kendi içeriği birincil, repost yardımcı.</summary>
public enum ProfileSource
{
    Bio,
    OwnPost,
    Highlight,
    Repost,
}

/// <summary>Not türü. <see cref="Sensitive"/> ve <see cref="Irrelevant"/> sunucuda atılır, hiç kullanılmaz.</summary>
public enum ProfileNoteKind
{
    Interest,
    HumorStyle,
    Place,
    Pet,
    Activity,
    Sensitive,
    Irrelevant,
}

/// <summary>Bir ekrandan çıkarılan kısa not (≤ 120 karakter; isim, kullanıcı adı, görünüş yok).</summary>
public sealed record ProfileNote(ProfileSource Source, ProfileNoteKind Kind, string Note);

/// <summary>
/// Profil oturumu (ADR-039): toplanan ekranların notları. Sunucu saklamaz; şifreli <c>profile_token</c> içinde
/// istemci belleğinde taşınır. Görüntü içermez. <c>Locked</c>: reşit olmama işareti görüldü, oturum kullanılamaz.
/// </summary>
public sealed record ProfileSession(
    ReplyLanguage Language,
    int Screens,
    IReadOnlyList<ProfileNote> Notes,
    AgeBand AgeBand,
    bool Locked,
    DateTimeOffset ExpiresAt)
{
    public static ProfileSession Empty(ReplyLanguage language, DateTimeOffset expiresAt) =>
        new(language, 0, [], AgeBand.Unknown, false, expiresAt);
}

public enum ProfileNotesStatus
{
    Ok,

    /// <summary>Ekranda profil yok veya alakasız hassas içerik; ekran sayılmaz.</summary>
    Unsupported,

    /// <summary>Reşit olmama işareti: oturum kilitlenir, notlar silinir (§4.6).</summary>
    MinorSuspected,

    /// <summary>En fazla ekran sayısına ulaşıldı.</summary>
    Full,
}

public sealed record ProfileNotesResult(ProfileNotesStatus Status, ProfileSession Session, int Added);

/// <summary>Bir ekranın not çıkarımı girdisi. <c>ScreenText</c> yalnızca offline eval içindir.</summary>
public sealed record ProfileScreenInput(
    ProfileSession? Previous,
    ReadOnlyMemory<byte>? Image,
    string? ImageMediaType,
    string? ScreenText,
    ReplyLanguage Language);

public sealed record ProfileGenerateInput(ProfileSession Session, int? ManualAge, IReadOnlyList<StyleTrace> History);

public sealed class ProfileOptions
{
    public const string SectionName = "Profile";

    /// <summary>Not çıkarımı için ucuz model (ADR-039). Kaynak: claude-api skill model tablosu, <c>docs/versions.md</c>.</summary>
    public string NotesModel { get; set; } = "claude-haiku-5-5";

    /// <summary>Bir profil oturumunda en fazla ekran; hak kademelerinin üst sınırıyla birlikte uygulanır.</summary>
    public int MaxScreens { get; set; } = 50;

    public int MaxNotesPerScreen { get; set; } = 12;

    /// <summary>Token'da taşınan en fazla not (üretim promptunu sınırlar).</summary>
    public int MaxNotes { get; set; } = 80;

    public int MaxNoteLength { get; set; } = 120;

    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public int MaxOutputTokens { get; set; } = 1500;
}

/// <summary>Profil üretiminin analiz sonucuna ek bilgisi: kişisel içerik az ise kartta not gösterilir (§4.10).</summary>
public sealed record ProfileGenerateResult(AnalysisResult Analysis, bool LowPersonalContent);
