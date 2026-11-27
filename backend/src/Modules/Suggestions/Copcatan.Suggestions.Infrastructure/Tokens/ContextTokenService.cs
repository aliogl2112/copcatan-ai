using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Copcatan.Suggestions.Application.Engine;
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
    private const string Prefix = "ct1.";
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
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(Payload.From(context), Json);
        var kid = Encoding.ASCII.GetBytes(_activeKid);
        var iv = RandomNumberGenerator.GetBytes(12);
        var output = new byte[1 + kid.Length + 12 + plaintext.Length + 16];
        output[0] = (byte)kid.Length;
        kid.CopyTo(output, 1);
        iv.CopyTo(output, 1 + kid.Length);
        var offset = 1 + kid.Length + 12;
        using (var gcm = new AesGcm(_keys[_activeKid], 16))
        {
            gcm.Encrypt(iv, plaintext, output.AsSpan(offset, plaintext.Length), output.AsSpan(offset + plaintext.Length, 16), Aad(_activeKid, userId, deviceId));
        }

        CryptographicOperations.ZeroMemory(plaintext);
        return Prefix + WebEncoders.Base64UrlEncode(output);
    }

    public (ContextTokenStatus Status, SuggestionContext? Context) Open(string? token, Guid userId, Guid deviceId)
    {
        if (token is null || token.Length > MaxTokenLength || !token.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return (ContextTokenStatus.Invalid, null);
        }

        byte[] data;
        try
        {
            data = WebEncoders.Base64UrlDecode(token[Prefix.Length..]);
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
            gcm.Decrypt(data.AsSpan(1 + data[0], 12), data.AsSpan(offset, plaintext.Length), data.AsSpan(data.Length - 16), plaintext, Aad(kid, userId, deviceId));
            var payload = JsonSerializer.Deserialize<Payload>(plaintext, Json);
            var context = payload?.ToContext();
            if (context is null)
            {
                return (ContextTokenStatus.Invalid, null);
            }

            return context.ExpiresAt <= _time.GetUtcNow() ? (ContextTokenStatus.Expired, null) : (ContextTokenStatus.Valid, context);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return (ContextTokenStatus.Invalid, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] Aad(string kid, Guid userId, Guid deviceId) =>
        Encoding.UTF8.GetBytes($"copcatan-ctx-v1\n{kid}\n{userId:N}\n{deviceId:N}");

    private sealed record Payload(long Exp, string L, string M, string P, string A, string As, string S, string G, string Sum, bool N, List<CardDto> C, List<TraceDto> H, int R = 0, List<TurnDto>? Tu = null, string? Sc = null, string? Tg = null, string? Go = null, string? Gs = null)
    {
        public static Payload From(SuggestionContext c) => new(
            c.ExpiresAt.ToUnixTimeSeconds(), Wire.Language(c.Language), Wire.Mode(c.Mode), c.Platform, Wire.Age(c.AgeBand), Wire.AgeSourceName(c.AgeSource),
            Wire.Stage(c.Stage), Wire.Signal(c.Signal), c.Summary, c.NoLaughOrEmoji,
            [.. c.Cards.Select(x => new CardDto(x.Id, x.Warmth, x.Boldness))],
            [.. c.History.Select(h => new TraceDto(Wire.Tone(h.Tone), h.Laugh, h.Emoji, h.Slang, h.Opener))], c.RefinesUsed,
            [.. c.Turns.Select(t => new TurnDto(Wire.SpeakerName(t.Speaker), t.TextShort))], Wire.Confidence(c.SpeakerConfidence),
            Wire.Target(c.Target), Wire.Goal(c.Goal), Wire.GoalStatusName(c.GoalStatus));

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
                [.. C.Select(x => new SuggestionCard(x.I, x.W, x.B))], history, DateTimeOffset.FromUnixTimeSeconds(Exp), Math.Max(0, R))
            {
                Turns = turns,
                SpeakerConfidence = Sc == "low" ? SpeakerConfidence.Low : SpeakerConfidence.High,
                Target = target,
                Goal = goal,
                GoalStatus = Gs switch { "applied" => GoalStatus.Applied, "blocked" => GoalStatus.Blocked, _ => GoalStatus.None },
            };
        }
    }

    private sealed record CardDto(string I, int W, int B);

    private sealed record TraceDto(string T, bool L, bool E, bool S, string O);

    private sealed record TurnDto(string S, string T);
}
