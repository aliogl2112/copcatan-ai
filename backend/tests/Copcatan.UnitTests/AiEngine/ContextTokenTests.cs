using System.Security.Cryptography;
using Copcatan.Suggestions.Application.Engine;
using Copcatan.Suggestions.Application.Style;
using Copcatan.Suggestions.Domain;
using Copcatan.Suggestions.Infrastructure.Tokens;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests.AiEngine;

public sealed class ContextTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid User = Guid.NewGuid();
    private static readonly Guid Device = Guid.NewGuid();

    private static SuggestionContext Context(DateTimeOffset expires) => new(
        ReplyLanguage.Tr, DetectedMode.Chat, "whatsapp", AgeBand.From25To34, AgeSource.User, ConversationStage.Flowing, OtherPartySignal.Engaged,
        "Karşı taraf kahve seviyor, son mesaj: hafta sonu ne yapıyorsun.", true,
        [new SuggestionCard("a1b2c3d4e5f6", SuggestionStyle.Flirty, 2)], [new StyleTrace(SuggestionStyle.Flirty, true, false, false, "hafta sonu")], expires)
    {
        UserGender = Gender.Female,
        OtherGender = Gender.Female,
    };

    private static ContextTokenService Service(MutableTime time, string kid = "k1", string? key = null, params (string Kid, string Key)[] extra)
    {
        var options = new ContextTokenOptions { ActiveKid = kid };
        options.Keys.Add(new ContextTokenKeyOptions { Kid = kid, Key = key ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) });
        foreach (var (k, v) in extra)
        {
            options.Keys.Add(new ContextTokenKeyOptions { Kid = k, Key = v });
        }

        return new ContextTokenService(Options.Create(options), time);
    }

    [Fact]
    public void Muhurlenen_baglam_ayni_kullanici_ve_cihazda_acilir()
    {
        var time = new MutableTime(Now);
        var service = Service(time);
        var context = Context(Now.AddMinutes(15));

        var token = service.Seal(context, User, Device);
        var (status, opened) = service.Open(token, User, Device);

        Assert.StartsWith("ct1.", token, StringComparison.Ordinal);
        Assert.DoesNotContain("kahve", token, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ContextTokenStatus.Valid, status);
        Assert.Equal(context.Summary, opened!.Summary);
        Assert.Equal(context.Cards, opened.Cards);
        Assert.Equal(context.History, opened.History);
        Assert.Equal(context.ExpiresAt, opened.ExpiresAt);
        Assert.Equal(AgeSource.User, opened.AgeSource);
        Assert.Equal(Gender.Female, opened.UserGender);
        Assert.Equal(Gender.Female, opened.OtherGender);
    }

    [Fact]
    public void Baska_hesapta_veya_cihazda_reddedilir()
    {
        var service = Service(new MutableTime(Now));
        var token = service.Seal(Context(Now.AddMinutes(15)), User, Device);

        Assert.Equal(ContextTokenStatus.Invalid, service.Open(token, Guid.NewGuid(), Device).Status);
        Assert.Equal(ContextTokenStatus.Invalid, service.Open(token, User, Guid.NewGuid()).Status);
    }

    [Fact]
    public void Suresi_dolunca_reddedilir()
    {
        var time = new MutableTime(Now);
        var service = Service(time);
        var token = service.Seal(Context(Now.AddMinutes(15)), User, Device);

        time.Now = Now.AddMinutes(15).AddSeconds(1);

        Assert.Equal(ContextTokenStatus.Expired, service.Open(token, User, Device).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ct1.")]
    [InlineData("ct1.!!!")]
    [InlineData("baska-bir-sey")]
    public void Bozuk_token_reddedilir(string? token) =>
        Assert.Equal(ContextTokenStatus.Invalid, Service(new MutableTime(Now)).Open(token, User, Device).Status);

    [Fact]
    public void Tek_bit_degisikligi_reddedilir_ve_bilinmeyen_anahtar_acilmaz()
    {
        var service = Service(new MutableTime(Now));
        var token = service.Seal(Context(Now.AddMinutes(15)), User, Device);
        var chars = token.ToCharArray();
        chars[^5] = chars[^5] == 'A' ? 'B' : 'A';

        Assert.Equal(ContextTokenStatus.Invalid, service.Open(new string(chars), User, Device).Status);
        Assert.Equal(ContextTokenStatus.Invalid, Service(new MutableTime(Now)).Open(token, User, Device).Status);
    }

    [Fact]
    public void Rotasyonda_eski_anahtarla_muhurlenen_token_acilir()
    {
        var oldKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var time = new MutableTime(Now);
        var token = Service(time, "k1", oldKey).Seal(Context(Now.AddMinutes(15)), User, Device);

        var rotated = Service(time, "k2", null, ("k1", oldKey));

        Assert.Equal(ContextTokenStatus.Valid, rotated.Open(token, User, Device).Status);
    }
}
