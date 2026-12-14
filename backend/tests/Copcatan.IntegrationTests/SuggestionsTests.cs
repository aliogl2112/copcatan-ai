using System.Net;
using System.Security.Cryptography;
using System.Text;
using Copcatan.BuildingBlocks.Configuration;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.Suggestions.Infrastructure.Ai;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Copcatan.IntegrationTests;

/// <summary>F3 AI motoru uçları: zarf, Play Integrity, entitlement, kota, rate limit, context token, veri saklamama (§4, §8, §13).</summary>
public sealed class SuggestionsTests(SqlServerFixture fixture)
{
    private static readonly AnalyzeRequestHeader Tr = new("tr", false, null, null);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<SuggestionsClient> ClientAsync(bool premium = true, ApiFactory? factory = null) =>
        SuggestionsClient.CreateAsync(factory ?? fixture.Factory, Ct, premium);

    [Fact]
    public async Task Analiz_zarf_icinde_uc_ton_ve_context_token_doner()
    {
        var client = await ClientAsync();

        var (response, body) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("mesafeli", raw, StringComparison.Ordinal);
        Assert.Equal("ok", body!.Status);
        Assert.Equal(["arkadasca", "flortoz", "curetkar"], body.Suggestions.Select(s => s.Tone));
        Assert.Equal("estimated", body.AgeSource);
        Assert.StartsWith("ct1.", body.ContextToken, StringComparison.Ordinal);
        Assert.InRange(body.ContextExpiresIn!.Value, 890, 900);
    }

    [Fact]
    public async Task Hak_yoksa_402_insufficient_credits_ve_hak_dusmez()
    {
        var client = await ClientAsync(premium: false);

        var (response, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);

        Assert.Equal(HttpStatusCode.PaymentRequired, response.StatusCode);
        Assert.Equal("insufficient_credits", await AuthClient.ProblemCodeAsync(response, Ct));
        Assert.Equal(0, await client.BalanceAsync(Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("rooted")]
    public async Task Play_integrity_olmadan_veya_kok_cihazda_403(string mode)
    {
        var client = await ClientAsync();

        var (response, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct, integrityMode: mode);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("integrity_failed", await AuthClient.ProblemCodeAsync(response, Ct));
    }

    [Fact]
    public async Task Elle_18_alti_yas_ve_model_resit_olmayan_izlenimi_oneri_ve_token_uretmez()
    {
        var client = await ClientAsync();

        var (_, manual) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { OtherPartyAge = 16 }, SuggestionsClient.Png(), Ct);
        var (_, model) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { OtherPartyAge = 30 }, SuggestionsClient.Png("MODE=minor"), Ct);

        foreach (var body in new[] { manual!, model! })
        {
            Assert.Equal("minor_suspected", body.Status);
            Assert.Empty(body.Suggestions);
            Assert.Null(body.ContextToken);
            Assert.True(body.Safety.MinorSuspected);
        }
    }

    [Fact]
    public async Task Gecersiz_gorsel_ve_bozuk_zarf_reddedilir()
    {
        var client = await ClientAsync();

        var (gif, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, Encoding.ASCII.GetBytes("GIF89a-sahte-gorsel-icerigi-burada"), Ct);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, gif.StatusCode);

        using var broken = await client.PostRawAsync(SuggestionsEndpoints.AnalyzePath, "{\"v\":1}"u8.ToArray(), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.Equal(EnvelopeErrors.Invalid, await AuthClient.ProblemCodeAsync(broken, Ct));
    }

    [Fact]
    public async Task Ayni_zarf_ikinci_kez_kabul_edilmez_ve_eski_zaman_damgasi_reddedilir()
    {
        var client = await ClientAsync();
        var (body, _) = await client.SealAsync(SuggestionsEndpoints.AnalyzePath, AnalyzeFrame.Write(Tr, SuggestionsClient.Png()), Ct);

        using var first = await client.PostRawAsync(SuggestionsEndpoints.AnalyzePath, body, Ct);
        using var second = await client.PostRawAsync(SuggestionsEndpoints.AnalyzePath, body, Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(EnvelopeErrors.Replay, await AuthClient.ProblemCodeAsync(second, Ct));

        var (stale, _) = await client.SealAsync(SuggestionsEndpoints.AnalyzePath, AnalyzeFrame.Write(Tr, SuggestionsClient.Png()), Ct, DateTimeOffset.UtcNow.AddMinutes(-20));
        using var staleResponse = await client.PostRawAsync(SuggestionsEndpoints.AnalyzePath, stale, Ct);
        Assert.Equal(EnvelopeErrors.Stale, await AuthClient.ProblemCodeAsync(staleResponse, Ct));
    }

    [Fact]
    public async Task Zarf_anahtari_sabitlenmis_imza_anahtariyla_dogrulanir()
    {
        var client = await ClientAsync();

        var key = await client.EnvelopeKeyAsync(Ct);

        var ring = fixture.Factory.Services.GetRequiredService<EnvelopeKeyRing>();
        using var pinned = ECDsa.Create();
        pinned.ImportSubjectPublicKeyInfo(ring.Signer.ExportSubjectPublicKeyInfo(), out _);
        var payload = Encoding.UTF8.GetBytes(EnvelopeCrypto.KeySignaturePayload(key.Kid, key.PublicKey, key.ExpiresAt));
        Assert.True(pinned.VerifyData(payload, WebEncoders.Base64UrlDecode(key.Signature), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.False(pinned.VerifyData(Encoding.UTF8.GetBytes(EnvelopeCrypto.KeySignaturePayload(key.Kid, key.PublicKey, key.ExpiresAt + 1)), WebEncoders.Base64UrlDecode(key.Signature), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.Equal(EnvelopeCrypto.Algorithm, key.Alg);
        Assert.InRange(key.ServerTime, DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeMilliseconds(), DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Ton_duzeltme_context_token_ile_calisir_baska_hesabin_tokeni_reddedilir()
    {
        var client = await ClientAsync();
        var (_, analysis) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        var flirty = analysis!.Suggestions.Single(s => s.Tone == "flortoz");

        var (ok, refined) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = analysis.ContextToken, SuggestionId = flirty.Id, CurrentText = flirty.Text, Action = "more_flirty" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("ok", refined!.Status);
        Assert.Equal("flortoz", refined.Suggestion!.Tone);
        Assert.NotEqual(analysis.ContextToken, refined.ContextToken);
        Assert.InRange(refined.ContextExpiresIn, 1, analysis.ContextExpiresIn!.Value);

        var (chained, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = refined.ContextToken, SuggestionId = refined.Suggestion.Id, CurrentText = refined.Suggestion.Text, Action = "more_distant" }, Ct);
        Assert.Equal(HttpStatusCode.OK, chained.StatusCode);

        var other = await ClientAsync();
        var (foreign, _) = await other.RefineAsync<RefineResponse>(
            new { ContextToken = analysis.ContextToken, SuggestionId = flirty.Id, CurrentText = flirty.Text, Action = "more_flirty" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Equal("context_token_invalid", await AuthClient.ProblemCodeAsync(foreign, Ct));

        var (unknown, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = analysis.ContextToken, SuggestionId = "yok", CurrentText = "x", Action = "regenerate" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Belirli_mesaj_hedefi_dokunma_konumu_ister_ve_secili_mesaja_cevap_verir()
    {
        var client = await ClientAsync();

        var (missing, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { Target = "selected" }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var (outside, _) = await client.AnalyzeAsync<AnalyzeResponse>(
            Tr with { Target = "selected", SelectedPoint = new PointDto(1.5, 0.2) }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        var (badGoal, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { Goal = "explicit" }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, badGoal.StatusCode);

        var (ok, body) = await client.AnalyzeAsync<AnalyzeResponse>(
            Tr with { Target = "selected", SelectedPoint = new PointDto(0.3, 0.6), Goal = "steer_flirty" }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("selected_message", body!.ReplyTarget);
        Assert.Equal("steer_flirty", body.Goal);
        Assert.Equal(["other", "unknown"], body.Turns!.Select(t => t.Speaker));
    }

    [Fact]
    public async Task Secilen_mod_basliktan_okunur_bilinmeyen_mod_geriye_uyumlu_kabul_edilir()
    {
        var client = await ClientAsync();

        var (chat, chatBody) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { Mode = "chat" }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.OK, chat.StatusCode);
        Assert.Equal("chat", chatBody!.DetectedMode);

        // Seçim yalnızca ipucu: görsel seçilip sohbet ekranı gelirse algılanan mod döner, istemci moda geçmeyi önerir.
        var (mismatch, mismatchBody) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { Mode = "image" }, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal(HttpStatusCode.OK, mismatch.StatusCode);
        Assert.Equal("chat", mismatchBody!.DetectedMode);

        var (unknown, unknownBody) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { Mode = "video" }, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal("ok", unknownBody!.Status);
    }

    [Fact]
    public async Task Dusuk_konusan_guveninde_duzeltme_ekransiz_uc_oneri_uretir_ucretsiz_haktan_sayilir()
    {
        var client = await ClientAsync();
        var (_, analysis) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png("MODE=chat"), Ct);
        Assert.Equal("low", analysis!.SpeakerConfidence);
        var before = await client.BalanceAsync(Ct);

        var (bad, _) = await client.RefineAsync<AnalyzeResponse>(new { ContextToken = analysis.ContextToken, Action = "correct_speaker", Speaker = "unknown" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var (ok, corrected) = await client.RefineAsync<AnalyzeResponse>(new { ContextToken = analysis.ContextToken, Action = "correct_speaker", Speaker = "other" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("ok", corrected!.Status);
        Assert.Equal(3, corrected.Suggestions.Count);
        Assert.Equal("high", corrected.SpeakerConfidence);
        Assert.Equal("other", corrected.Turns![^1].Speaker);
        Assert.NotEqual(analysis.ContextToken, corrected.ContextToken);
        Assert.Equal(before, await client.BalanceAsync(Ct));

        var (_, photo) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        var (photoFix, _) = await client.RefineAsync<AnalyzeResponse>(new { ContextToken = photo!.ContextToken, Action = "correct_speaker", Speaker = "user" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, photoFix.StatusCode);
    }

    [Fact]
    public async Task Tokensiz_oneri_uclari_401()
    {
        using var http = fixture.Factory.CreateClient();

        using var key = await http.GetAsync(new Uri(SuggestionsEndpoints.EnvelopeKeyPath, UriKind.Relative), Ct);
        using var analyze = await http.PostAsync(new Uri(SuggestionsEndpoints.AnalyzePath, UriKind.Relative), new ByteArrayContent([1]), Ct);
        using var refine = await http.PostAsync(new Uri(SuggestionsEndpoints.RefinePath, UriKind.Relative), new ByteArrayContent([1]), Ct);

        Assert.All(new[] { key, analyze, refine }, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }

    [Fact]
    public async Task Iade_penceresinde_gunluk_sinir_dolunca_429_basarisiz_uretim_sayilmaz()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, settings: new Dictionary<string, string>
        {
            ["Credits:RefundWindow:DailyLimit"] = "1",
        });
        var client = await ClientAsync(factory: factory);
        await client.AddRecentPurchaseAsync(Ct);

        var (down, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png("MODE=down"), Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        Assert.Equal(SuggestionErrors.AiUnavailable, await AuthClient.ProblemCodeAsync(down, Ct));

        var (first, analysis) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Ton düzeltme ağırlığı 1/4: kota dolu olsa da analiz birimi ayrı sayılmaz, burada dolu kotada reddedilir.
        var (second, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal(SuggestionErrors.QuotaExceeded, await AuthClient.ProblemCodeAsync(second, Ct));
        Assert.True(second.Headers.RetryAfter?.Delta > TimeSpan.Zero);

        var (refine, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = analysis!.ContextToken, SuggestionId = analysis.Suggestions[0].Id, CurrentText = analysis.Suggestions[0].Text, Action = "regenerate" }, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, refine.StatusCode);
    }

    [Fact]
    public async Task Dakikalik_analiz_siniri_429()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, settings: new Dictionary<string, string>
        {
            ["RateLimiting:Policies:suggest-analyze:PermitLimit"] = "1",
        });
        var client = await ClientAsync(factory: factory);

        var (first, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);
        var (second, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("rate_limited", await AuthClient.ProblemCodeAsync(second, Ct));
    }

    [Fact]
    public async Task Ekran_goruntusu_diskte_dbde_redisde_ve_logda_kalici_degil()
    {
        // §13: otomatik testle kanıt. Görselin içine benzersiz işaret gömülür; istekten sonra hiçbir depoda aranır ve bulunmaz.
        var marker = "SCREENSHOT-" + Guid.NewGuid().ToString("N");
        var started = DateTime.UtcNow.AddSeconds(-1);
        using var logs = new LogCapture();
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, logCapture: logs);
        var client = await ClientAsync(factory: factory);
        var image = SuggestionsClient.Png(marker);

        var (response, body) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, image, Ct);
        var (refine, _) = await client.RefineAsync<RefineResponse>(
            new { ContextToken = body!.ContextToken, SuggestionId = body.Suggestions[0].Id, CurrentText = body.Suggestions[0].Text, Action = "regenerate" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refine.StatusCode);
        Assert.DoesNotContain(marker, logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(image)[..40], logs.Text, StringComparison.Ordinal);
        Assert.Equal(0, await CountInDatabaseAsync(fixture.SqlConnectionString, marker));
        Assert.False(await RedisContainsAsync(fixture.RedisConnectionString, marker));
        Assert.Empty(FilesContaining(Path.GetTempPath(), started, marker));
        Assert.Empty(FilesContaining(AppContext.BaseDirectory, started, marker));
    }

    [Fact]
    public async Task Uzaktan_kill_switch_503_doner()
    {
        await using var factory = new ApiFactory(fixture.SqlConnectionString, fixture.RedisConnectionString, configureServices: s =>
        {
            s.RemoveAll<IAppConfig>();
            s.AddSingleton<IAppConfig>(new KillSwitchConfig());
        });
        var client = await ClientAsync(factory: factory);

        var (response, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr, SuggestionsClient.Png(), Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(SuggestionErrors.AiDisabled, await AuthClient.ProblemCodeAsync(response, Ct));
        Assert.NotNull(response.Headers.RetryAfter);
    }

    private static async Task<int> CountInDatabaseAsync(string connectionString, string marker)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        var columns = new List<(string Schema, string Table, string Column, bool Binary)>();
        await using (var list = new SqlCommand(
            "SELECT c.TABLE_SCHEMA, c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS c JOIN INFORMATION_SCHEMA.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME WHERE t.TABLE_TYPE = 'BASE TABLE' AND c.DATA_TYPE IN ('nvarchar','varchar','nchar','char','varbinary','binary')",
            connection))
        await using (var reader = await list.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                var type = reader.GetString(3);
                columns.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), type.Contains("binary", StringComparison.Ordinal)));
            }
        }

        Assert.NotEmpty(columns);
        var total = 0;
        foreach (var (schema, table, column, binary) in columns)
        {
            // Tanımlayıcılar QUOTENAME ile sunucuda kaçışlanır; işaret değeri parametredir.
            const string Sql = """
                DECLARE @sql nvarchar(max) = N'SELECT @c = COUNT(*) FROM ' + QUOTENAME(@s) + N'.' + QUOTENAME(@t) + N' WHERE CHARINDEX('
                    + CASE WHEN @b = 1 THEN N'@mb, ' + QUOTENAME(@col) ELSE N'@m, CAST(' + QUOTENAME(@col) + N' AS nvarchar(max))' END + N') > 0';
                DECLARE @c int;
                EXEC sp_executesql @sql, N'@m nvarchar(100), @mb varbinary(100), @c int OUTPUT', @m = @m, @mb = @mb, @c = @c OUTPUT;
                SELECT @c;
                """;
            await using var command = new SqlCommand(Sql, connection);
            command.Parameters.AddWithValue("@s", schema);
            command.Parameters.AddWithValue("@t", table);
            command.Parameters.AddWithValue("@col", column);
            command.Parameters.AddWithValue("@b", binary);
            command.Parameters.AddWithValue("@m", marker);
            command.Parameters.AddWithValue("@mb", Encoding.ASCII.GetBytes(marker));
            total += (int)(await command.ExecuteScalarAsync(Ct))!;
        }

        return total;
    }

    private static async Task<bool> RedisContainsAsync(string connectionString, string marker)
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(connectionString + ",allowAdmin=true");
        var server = redis.GetServer(redis.GetEndPoints()[0]);
        var db = redis.GetDatabase();
        await foreach (var key in server.KeysAsync(pattern: "*"))
        {
            if (key.ToString().Contains(marker, StringComparison.Ordinal))
            {
                return true;
            }

            if (await db.KeyTypeAsync(key) == RedisType.String && ((string?)await db.StringGetAsync(key))?.Contains(marker, StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> FilesContaining(string root, DateTime since, string marker)
    {
        var hits = new List<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var needle = Encoding.ASCII.GetBytes(marker);
        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            try
            {
                var info = new FileInfo(path);
                if (info.LastWriteTimeUtc < since || info.Length > 10 * 1024 * 1024)
                {
                    continue;
                }

                if (File.ReadAllBytes(path).AsSpan().IndexOf(needle) >= 0)
                {
                    hits.Add(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return hits;
    }

    private sealed class KillSwitchConfig : IAppConfig
    {
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(key == AiConfigKeys.Enabled ? "false" : null);

        public Task SetAsync(string key, string value, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task Cinsiyet_alani_kabul_edilir_gecersiz_deger_400()
    {
        var client = await ClientAsync();

        var (ok, body) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { UserGender = "male", OtherGender = "male" }, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("ok", body!.Status);

        var (bad, _) = await client.AnalyzeAsync<AnalyzeResponse>(Tr with { OtherGender = "other" }, SuggestionsClient.Png(), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }
}
