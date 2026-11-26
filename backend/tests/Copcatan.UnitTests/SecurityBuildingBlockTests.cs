using System.Security.Cryptography;
using Copcatan.BuildingBlocks.Security;
using Copcatan.BuildingBlocks.Security.Cryptography;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.BuildingBlocks.Security.Tokens;
using Copcatan.Identity.Domain;
using Microsoft.Extensions.Options;

namespace Copcatan.UnitTests;

public sealed class FieldEncryptorTests
{
    private const string Purpose = "identity.users.email";

    private static (FieldEncryptor Encryptor, FieldEncryptionKeyRing Ring, Dictionary<int, byte[]> Keys, byte[] Blind) Create(int active = 1)
    {
        var keys = new Dictionary<int, byte[]> { [1] = RandomNumberGenerator.GetBytes(32), [2] = RandomNumberGenerator.GetBytes(32) };
        var blind = RandomNumberGenerator.GetBytes(32);
        var ring = new FieldEncryptionKeyRing();
        ring.Load(keys, active, blind);
        return (new FieldEncryptor(ring), ring, keys, blind);
    }

    [Fact]
    public void Sifrelenen_deger_cozulur_ve_her_seferinde_farkli_sifreli_metin_uretilir()
    {
        var (encryptor, _, _, _) = Create();

        var a = encryptor.Protect("kisi@example.com", Purpose);
        var b = encryptor.Protect("kisi@example.com", Purpose);

        Assert.Equal("kisi@example.com", encryptor.Decrypt(a.Ciphertext, a.KeyVersion, Purpose));
        Assert.NotEqual(a.Ciphertext, b.Ciphertext);
        Assert.Equal(a.BlindIndex, b.BlindIndex);
        Assert.Equal(1, a.KeyVersion);
    }

    [Fact]
    public void Sonuc_EncryptedField_sozlesmesine_uyar()
    {
        var (encryptor, _, _, _) = Create();
        var value = encryptor.Protect(new string('x', FieldEncryptor.MaxPlaintextBytes), Purpose);
        var user = User.Register("sub", DateTimeOffset.UtcNow);

        user.SetEncryptedEmail(value.Ciphertext, value.BlindIndex, value.KeyVersion);

        Assert.Equal(EncryptedField.MaxCiphertextLength, value.Ciphertext.Length);
        Assert.Throws<ArgumentException>(() => encryptor.Protect(new string('x', FieldEncryptor.MaxPlaintextBytes + 1), Purpose));
    }

    [Fact]
    public void Degistirilmis_sifreli_metin_cozulmez()
    {
        var (encryptor, _, _, _) = Create();
        var value = encryptor.Protect("gizli", Purpose);
        value.Ciphertext[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => encryptor.Decrypt(value.Ciphertext, value.KeyVersion, Purpose));
    }

    [Fact]
    public void Baska_kolonun_amaciyla_veya_surumuyle_cozulmez()
    {
        var (encryptor, _, _, _) = Create();
        var value = encryptor.Protect("gizli", Purpose);

        Assert.ThrowsAny<CryptographicException>(() => encryptor.Decrypt(value.Ciphertext, value.KeyVersion, "identity.devices.identifier"));
        Assert.ThrowsAny<CryptographicException>(() => encryptor.Decrypt(value.Ciphertext, 2, Purpose));
        Assert.ThrowsAny<CryptographicException>(() => encryptor.Decrypt(value.Ciphertext, 99, Purpose));
    }

    [Fact]
    public void Rotasyonda_eski_surum_cozulur_yeni_yazimlar_aktif_surumle()
    {
        var (oldEncryptor, _, keys, blind) = Create(active: 1);
        var old = oldEncryptor.Protect("eski", Purpose);
        var ring = new FieldEncryptionKeyRing();
        ring.Load(keys, 2, blind);
        var rotated = new FieldEncryptor(ring);

        var fresh = rotated.Protect("yeni", Purpose);

        Assert.Equal("eski", rotated.Decrypt(old.Ciphertext, old.KeyVersion, Purpose));
        Assert.Equal(2, fresh.KeyVersion);
        // Blind index sürümden bağımsız: aramalar rotasyondan etkilenmez.
        Assert.Equal(old.BlindIndex, rotated.BlindIndex("eski", Purpose));
    }

    [Fact]
    public void Blind_index_amaca_gore_ayrisir_ve_32_bayt()
    {
        var (encryptor, _, _, _) = Create();

        var email = encryptor.BlindIndex("deger", Purpose);
        var device = encryptor.BlindIndex("deger", "identity.devices.identifier");

        Assert.Equal(EncryptedField.BlindIndexLength, email.Length);
        Assert.NotEqual(email, device);
    }

    [Fact]
    public void Aktif_surum_tanimli_degilse_yuklenmez()
    {
        var ring = new FieldEncryptionKeyRing();

        Assert.Throws<InvalidOperationException>(() => ring.Load(new Dictionary<int, byte[]> { [1] = new byte[32] }, 2, new byte[32]));
    }

    [Fact]
    public async Task Yerel_KEK_sarar_ve_acar_yanlis_KEK_acamaz()
    {
        var kek = new LocalKeyEncryptionKey(RandomNumberGenerator.GetBytes(32));
        var other = new LocalKeyEncryptionKey(RandomNumberGenerator.GetBytes(32));
        var dek = RandomNumberGenerator.GetBytes(32);

        var wrapped = await kek.WrapAsync(dek, TestContext.Current.CancellationToken);

        Assert.Equal(dek, await kek.UnwrapAsync(wrapped, TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<CryptographicException>(() => other.UnwrapAsync(wrapped, TestContext.Current.CancellationToken));
    }
}

public sealed class PlayIntegrityEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);
    private static readonly PlayIntegrityOptions Options = new() { PackageName = "ai.copcatan.app", MaxTokenAge = TimeSpan.FromMinutes(2) };

    private static IntegrityVerdict Valid(string hash = "h") =>
        new("ai.copcatan.app", hash, Now.AddSeconds(-10).ToUnixTimeMilliseconds(), "PLAY_RECOGNIZED", ["MEETS_DEVICE_INTEGRITY"], "LICENSED");

    [Fact]
    public void Gecerli_verdict_kabul_edilir() =>
        Assert.Null(PlayIntegrityEvaluator.Evaluate(Valid(), "h", Options, Now));

    public static TheoryData<string, string> Hatalar => new()
    {
        { "null", IntegrityFailureReasons.Invalid },
        { "paket", IntegrityFailureReasons.PackageMismatch },
        { "ozet", IntegrityFailureReasons.RequestMismatch },
        { "eski", IntegrityFailureReasons.Stale },
        { "gelecek", IntegrityFailureReasons.Stale },
        { "uygulama", IntegrityFailureReasons.AppUnrecognized },
        { "cihaz", IntegrityFailureReasons.Device },
    };

    [Theory]
    [MemberData(nameof(Hatalar))]
    public void Gecersiz_verdict_nedenle_reddedilir(string kind, string expected)
    {
        var v = Valid();
        IntegrityVerdict? verdict = kind switch
        {
            "null" => null,
            "paket" => v with { RequestPackageName = "com.repackaged" },
            "ozet" => v with { RequestHash = "baska" },
            "eski" => v with { TimestampMillis = Now.AddMinutes(-5).ToUnixTimeMilliseconds() },
            "gelecek" => v with { TimestampMillis = Now.AddMinutes(5).ToUnixTimeMilliseconds() },
            "uygulama" => v with { AppRecognitionVerdict = "UNRECOGNIZED_VERSION" },
            _ => v with { DeviceRecognitionVerdicts = ["MEETS_VIRTUAL_INTEGRITY"] },
        };

        Assert.Equal(expected, PlayIntegrityEvaluator.Evaluate(verdict, "h", Options, Now));
    }

    [Fact]
    public void Lisans_zorunluysa_lisanssiz_reddedilir()
    {
        var options = new PlayIntegrityOptions { PackageName = "ai.copcatan.app", RequireLicensed = true };

        Assert.Equal(IntegrityFailureReasons.Unlicensed, PlayIntegrityEvaluator.Evaluate(Valid() with { AppLicensingVerdict = "UNLICENSED" }, "h", options, Now));
    }

    [Fact]
    public void Istek_ozeti_yontem_yol_cihaz_ve_govdeye_baglidir()
    {
        var baseline = RequestHash.Compute("POST", "/v1/auth/google", "cihaz-0000000000000", "{}"u8);

        Assert.Equal(43, baseline.Length);
        Assert.Equal(baseline, RequestHash.Compute("post", "/v1/auth/google", "cihaz-0000000000000", "{}"u8));
        Assert.NotEqual(baseline, RequestHash.Compute("POST", "/v1/auth/refresh", "cihaz-0000000000000", "{}"u8));
        Assert.NotEqual(baseline, RequestHash.Compute("POST", "/v1/auth/google", "cihaz-1111111111111", "{}"u8));
        Assert.NotEqual(baseline, RequestHash.Compute("POST", "/v1/auth/google", "cihaz-0000000000000", "{ }"u8));
    }

    [Theory]
    [InlineData("abcdefghijklmnop", true)]
    [InlineData("dev-0123456789abcdef0123456789abcdef", true)]
    [InlineData("kisa", false)]
    [InlineData("bosluk iceren deger 123", false)]
    [InlineData("ğüşiöç-0123456789", false)]
    public void Cihaz_kimligi_bicimi_dogrulanir(string value, bool valid) =>
        Assert.Equal(valid, DeviceIdHeader.IsValid(value));
}

public sealed class JwtSigningKeyRingTests
{
    private static string NewPem() => System.Security.Cryptography.ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportPkcs8PrivateKeyPem();

    [Fact]
    public void Aktif_anahtar_imzalar_tum_anahtarlar_dogrular_bilinmeyen_kid_cozulmez()
    {
        var options = new JwtOptions { ActiveKid = "k2" };
        options.SigningKeys.Add(new JwtSigningKeyOptions { Kid = "k1", PrivateKeyPem = NewPem() });
        options.SigningKeys.Add(new JwtSigningKeyOptions { Kid = "k2", PrivateKeyPem = NewPem() });

        var ring = new JwtSigningKeyRing(Microsoft.Extensions.Options.Options.Create(options));

        Assert.Equal("k2", ring.Active.Key.KeyId);
        Assert.Equal(2, ring.ValidationKeys.Count());
        Assert.Single(ring.Resolve("k1"));
        Assert.Empty(ring.Resolve("yok"));
        Assert.Empty(ring.Resolve(null));
    }

    [Fact]
    public void P256_disi_anahtar_veya_eksik_aktif_kid_reddedilir()
    {
        var p384 = new JwtOptions { ActiveKid = "k" };
        p384.SigningKeys.Add(new JwtSigningKeyOptions { Kid = "k", PrivateKeyPem = System.Security.Cryptography.ECDsa.Create(ECCurve.NamedCurves.nistP384).ExportPkcs8PrivateKeyPem() });
        var noActive = new JwtOptions();
        noActive.SigningKeys.Add(new JwtSigningKeyOptions { Kid = "k", PrivateKeyPem = NewPem() });

        Assert.Throws<InvalidOperationException>(() => new JwtSigningKeyRing(Options.Create(p384)));
        Assert.Throws<InvalidOperationException>(() => new JwtSigningKeyRing(Options.Create(noActive)));
    }
}
