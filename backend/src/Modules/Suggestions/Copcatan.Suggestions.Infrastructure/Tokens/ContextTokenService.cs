using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Profile;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Copcatan.Suggestions.Infrastructure.Tokens;

/// <summary>
/// <c>context_token</c> anahtarları (§8, ADR-020). <see cref="Copcatan.BuildingBlocks.Security.Cryptography.IFieldEncryptor"/>'dan
/// ayrı; yalnızca bu token için. 32 baytlık anahtarlar Key Vault sırrından gelir.
/// </summary>
public sealed class ContextTokenOptions
{
    public const string SectionName = "Suggestions:ContextToken";

    public string? ActiveKid { get; set; }

    public IList<ContextTokenKeyOptions> Keys { get; } = [];
}

public sealed class ContextTokenKeyOptions
{
    public string Kid { get; set; } = string.Empty;

    /// <summary>AES-256 anahtarı, base64 (32 bayt). Sır.</summary>
    public string Key { get; set; } = string.Empty;
}

public enum ContextTokenStatus
{
    Valid,
    Invalid,
    Expired,
}

/// <summary>
/// Mühürlü bağlam: AES-256-GCM (doğrulanmış şifreleme: GCM etiketi simetrik imzadır, değişen tek bit reddedilir).
/// AAD kullanıcı ve cihaz kimliğini içerir: başka hesapta veya cihazda açılmaz. Ömür içeride, şifreli.
/// Biçim: <c>ct1.</c> + base64url(kidLen | kid | iv(12) | şifreli metin | etiket(16)). Sunucu saklamaz.
/// </summary>
public sealed class ContextTokenService
{
    public const int MaxTokenLength = 8 * 1024;
    public const int MaxProfileTokenLength = 32 * 1024;
    private const string Prefix = "ct1.";
    private const string ProfilePrefix = "pt1.";

    /// <summary>AAD etiketi: v1 bağlam token'larıyla geriye uyumlu.</summary>
    private const string ContextLabel = "copcatan-ctx-v1";
    private const string ProfileLabel = "copcatan-profile-v1";
    private const string EphemeralKid = "ctx-dev-ephemeral";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 6 };

    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);
    private readonly string _activeKid;
    private readonly TimeProvider _time;

    public ContextTokenService(IOptions<ContextTokenOptions> options, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(options);
        _time = time;
        var o = options.Value;
        if (o.Keys.Count == 0)
        {
            _keys[EphemeralKid] = RandomNumberGenerator.GetBytes(32);
            _activeKid = EphemeralKid;
            return;
        }

        foreach (var k in o.Keys)
        {
            var bytes = Convert.FromBase64String(k.Key);
            if (bytes.Length != 32 || k.Kid.Length is 0 or > 32)
            {
                throw new InvalidOperationException($"Context token anahtarı '{k.Kid}' 32 bayt olmalı.");
            }

            _keys[k.Kid] = bytes;
        }

        _activeKid = o.ActiveKid is { } kid && _keys.ContainsKey(kid) ? kid : throw new InvalidOperationException("Suggestions:ContextToken:ActiveKid anahtarlarda yok.");
    }

    public string Seal(SuggestionContext context, Guid userId, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(context);
        return SealBytes(Prefix, ContextLabel, JsonSerializer.SerializeToUtf8Bytes(Payload.From(context), Json), userId, deviceId);
    }

    public (ContextTokenStatus Status, SuggestionContext? Context) Open(string? token, Guid userId, Guid deviceId)
    {
        var (status, plaintext) = OpenBytes(token, Prefix, ContextLabel, MaxTokenLength, userId, deviceId);
        if (plaintext is null)
        {
            return (status, null);
        }

        try
        {
            var context = JsonSerializer.Deserialize<Payload>(plaintext, Json)?.ToContext();
            if (context is null)
            {
                return (ContextTokenStatus.Invalid, null);
            }

            return context.ExpiresAt <= _time.GetUtcNow() ? (ContextTokenStatus.Expired, null) : (ContextTokenStatus.Valid, context);
        }
        catch (JsonException)
        {
            return (ContextTokenStatus.Invalid, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>
    /// <c>profile_token</c> (ADR-039): profil notları, aynı anahtarlar ve AES-256-GCM, ayrı önek ve AAD etiketi
    /// (bağlam token'ı yerine kullanılamaz). Kullanıcı + cihaza bağlı, ömür içeride.
    /// </summary>
    public string SealProfile(ProfileSession session, Guid userId, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(session);
        return SealBytes(ProfilePrefix, ProfileLabel, JsonSerializer.SerializeToUtf8Bytes(ProfilePayload.From(session), Json), userId, deviceId);
    }

    public (ContextTokenStatus Status, ProfileSession? Session) OpenProfile(string? token, Guid userId, Guid deviceId)
    {
        var (status, plaintext) = OpenBytes(token, ProfilePrefix, ProfileLabel, MaxProfileTokenLength, userId, deviceId);
        if (plaintext is null)
        {
            return (status, null);
        }

        try
        {
            var session = JsonSerializer.Deserialize<ProfilePayload>(plaintext, Json)?.ToSession();
            if (session is null)
            {
                return (ContextTokenStatus.Invalid, null);
            }

            return session.ExpiresAt <= _time.GetUtcNow() ? (ContextTokenStatus.Expired, null) : (ContextTokenStatus.Valid, session);
        }
        catch (JsonException)
        {
            return (ContextTokenStatus.Invalid, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private string SealBytes(string prefix, string label, byte[] plaintext, Guid userId, Guid deviceId)
    {
        var kid = Encoding.ASCII.GetBytes(_activeKid);
        var iv = RandomNumberGenerator.GetBytes(12);
        var output = new byte[1 + kid.Length + 12 + plaintext.Length + 16];
        output[0] = (byte)kid.Length;
        kid.CopyTo(output, 1);
        iv.CopyTo(output, 1 + kid.Length);
        var offset = 1 + kid.Length + 12;
        using (var gcm = new AesGcm(_keys[_activeKid], 16))
        {
            gcm.Encrypt(iv, plaintext, output.AsSpan(offset, plaintext.Length), output.AsSpan(offset + plaintext.Length, 16), Aad(label, _activeKid, userId, deviceId));
        }

        CryptographicOperations.ZeroMemory(plaintext);
        return prefix + WebEncoders.Base64UrlEncode(output);
    }

    /// <summary>Şifreyi çözer; başarıda düz metni döner (çağıran sıfırlar).</summary>
    private (ContextTokenStatus Status, byte[]? Plaintext) OpenBytes(string? token, string prefix, string label, int maxLength, Guid userId, Guid deviceId)
    {
        if (token is null || token.Length > maxLength || !token.StartsWith(prefix, StringComparison.Ordinal))
        {
            return (ContextTokenStatus.Invalid, null);
        }

        byte[] data;
        try
        {
            data = WebEncoders.Base64UrlDecode(token[prefix.Length..]);
        }
        catch (FormatException)
        {
            return (ContextTokenStatus.Invalid, null);
        }

        if (data.Length < 1 || data.Length < 1 + data[0] + 12 + 16)
        {
            return (ContextTokenStatus.Invalid, null);
        }

        var kid = Encoding.ASCII.GetString(data, 1, data[0]);
        if (!_keys.TryGetValue(kid, out var key))
        {
            return (ContextTokenStatus.Invalid, null);
        }

        var offset = 1 + data[0] + 12;
        var plaintext = new byte[data.Length - offset - 16];
        try
        {
            using var gcm = new AesGcm(key, 16);
            gcm.Decrypt(data.AsSpan(1 + data[0], 12), data.AsSpan(offset, plaintext.Length), data.AsSpan(data.Length - 16), plaintext, Aad(label, kid, userId, deviceId));
            return (ContextTokenStatus.Valid, plaintext);
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            return (ContextTokenStatus.Invalid, null);
        }
    }

    private static byte[] Aad(string label, string kid, Guid userId, Guid deviceId) =>
        Encoding.UTF8.GetBytes($"{label}\n{kid}\n{userId:N}\n{deviceId:N}");

    private sealed record ProfilePayload(long Exp, string L, int Sc, string A, bool K, List<NoteDto> N)
    {
        public static ProfilePayload From(ProfileSession s) => new(
            s.ExpiresAt.ToUnixTimeSeconds(), Wire.Language(s.Language), s.Screens, Wire.Age(s.AgeBand), s.Locked,
            [.. s.Notes.Select(n => new NoteDto(ProfileWire.Source(n.Source), ProfileWire.Kind(n.Kind), n.Note))]);

        public ProfileSession? ToSession()
        {
            if (Wire.ParseLanguage(L) is not { } language || Wire.ParseAge(A) is not { } age || N is null || Sc < 0)
            {
                return null;
            }

            var notes = new List<ProfileNote>(N.Count);
            foreach (var n in N)
            {
                if (ProfileWire.ParseSource(n.S) is not { } source || ProfileWire.ParseKind(n.K) is not { } kind || n.T is null)
                {
                    return null;
                }

                notes.Add(new ProfileNote(source, kind, n.T));
            }

            return new ProfileSession(language, Sc, notes, age, K, DateTimeOffset.FromUnixTimeSeconds(Exp));
        }
    }

    private sealed record NoteDto(string S, string K, string T);

    private sealed record Payload(long Exp, string L, string M, string P, string A, string As, string S, string G, string Sum, bool N, List<CardDto> C, List<TraceDto> H, int R = 0, List<TurnDto>? Tu = null, string? Sc = null, string? Tg = null, string? Go = null, string? Gs = null, string? Ug = null, string? Og = null)
    {
        public static Payload From(SuggestionContext c) => new(
            c.ExpiresAt.ToUnixTimeSeconds(), Wire.Language(c.Language), Wire.Mode(c.Mode), c.Platform, Wire.Age(c.AgeBand), Wire.AgeSourceName(c.AgeSource),
            Wire.Stage(c.Stage), Wire.Signal(c.Signal), c.Summary, c.NoLaughOrEmoji,
            [.. c.Cards.Select(x => new CardDto(x.Id, Wire.Tone(x.Style), x.Intensity))],
            [.. c.History.Select(h => new TraceDto(Wire.Tone(h.Tone), h.Laugh, h.Emoji, h.Slang, h.Opener))], c.RefinesUsed,
            [.. c.Turns.Select(t => new TurnDto(Wire.SpeakerName(t.Speaker), t.TextShort))], Wire.Confidence(c.SpeakerConfidence),
            Wire.Target(c.Target), Wire.Goal(c.Goal), Wire.GoalStatusName(c.GoalStatus), Wire.GenderName(c.UserGender), Wire.GenderName(c.OtherGender));

        public SuggestionContext? ToContext()
        {
            var language = Wire.ParseLanguage(L);
            var mode = Wire.ParseMode(M);
            var age = Wire.ParseAge(A);
            var stage = Wire.ParseStage(S);
            var signal = Wire.ParseSignal(G);
            if (language is null || mode is null || age is null || stage is null || signal is null || C is null || H is null || Sum is null || P is null)
            {
                return null;
            }

            var cards = new List<SuggestionCard>(C.Count);
            foreach (var card in C)
            {
                // Eski biçimli token (sıcaklık/cüretkârlık, ADR-061 öncesi) tonu taşımaz: geçersiz sayılır.
                if (card.I is null || Wire.ParseTone(card.T) is not { } style)
                {
                    return null;
                }

                cards.Add(new SuggestionCard(card.I, style, card.N));
            }

            var history = new List<StyleTrace>();
            foreach (var h in H)
            {
                if (Wire.ParseTone(h.T) is not { } tone)
                {
                    return null;
                }

                history.Add(new StyleTrace(tone, h.L, h.E, h.S, h.O ?? string.Empty));
            }

            var turns = new List<ChatTurn>();
            foreach (var t in Tu ?? [])
            {
                if (Wire.ParseSpeaker(t.S) is not { } speaker || t.T is null)
                {
                    return null;
                }

                turns.Add(new ChatTurn(speaker, t.T));
            }

            if (Wire.ParseTarget(Tg) is not { } target || Wire.ParseGoal(Go) is not { } goal)
            {
                return null;
            }

            return new SuggestionContext(
                language.Value, mode.Value, P, age.Value, As == "user" ? AgeSource.User : AgeSource.Estimated, stage.Value, signal.Value, Sum, N,
                cards, history, DateTimeOffset.FromUnixTimeSeconds(Exp), Math.Max(0, R))
            {
                Turns = turns,
                SpeakerConfidence = Sc == "low" ? SpeakerConfidence.Low : SpeakerConfidence.High,
                Target = target,
                Goal = goal,
                GoalStatus = Gs switch { "applied" => GoalStatus.Applied, "blocked" => GoalStatus.Blocked, _ => GoalStatus.None },
                UserGender = Wire.ParseGender(Ug) ?? Gender.Unknown,
                OtherGender = Wire.ParseGender(Og) ?? Gender.Unknown,
            };
        }
    }

    private sealed record CardDto(string I, string T, int N);

    private sealed record TraceDto(string T, bool L, bool E, bool S, string O);

    private sealed record TurnDto(string S, string T);
}
