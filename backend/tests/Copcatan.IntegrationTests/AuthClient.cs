using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.Identity.Infrastructure.Endpoints;

namespace Copcatan.IntegrationTests;

/// <summary>Mobil istemcinin giriş akışını taklit eder: nonce → ID token → Play Integrity özetli istek.</summary>
public sealed class AuthClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public HttpClient Http => http;

    public static string NewDeviceId() => "dev-" + Guid.NewGuid().ToString("N");

    public static string NewSubject() => "g-" + Guid.NewGuid().ToString("N");

    public async Task<string> GetNonceAsync(CancellationToken ct)
    {
        using var response = await http.PostAsync(new Uri("/v1/auth/nonce", UriKind.Relative), null, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<NonceResponse>(Json, ct))!.Nonce;
    }

    /// <summary>Gövde ve cihaz kimliği üzerinden requestHash hesaplar; <paramref name="integrityMode"/> sahte token kipidir.</summary>
    public async Task<HttpResponseMessage> PostWithIntegrityAsync(
        string path, object? body, string deviceId, CancellationToken ct, string integrityMode = "ok", string? hashOverride = null)
    {
        var json = body is null ? string.Empty : JsonSerializer.Serialize(body, Json);
        var bytes = Encoding.UTF8.GetBytes(json);
        var hash = hashOverride ?? RequestHash.Compute("POST", path, deviceId, bytes);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new ByteArrayContent(bytes),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Device-Id", deviceId);
        request.Headers.Add(PlayIntegritySetup.HeaderName, $"{integrityMode}:{hash}:{Guid.NewGuid():N}");
        return await http.SendAsync(request, ct);
    }

    /// <summary>Gerçek istemci gibi Android ID (16 hex) gönderir; varsayılan değer kurulum kimliğinden türetilir (aynı kurulum = aynı cihaz).
    /// <paramref name="deviceSignal"/> boş dize: sinyal hiç gönderilmez.</summary>
    public async Task<HttpResponseMessage> SignInRawAsync(string idToken, string deviceId, CancellationToken ct, bool adult = true, string terms = "2026-11", string? deviceSignal = null)
    {
        var signal = deviceSignal ?? SignalFor(deviceId);
        object body = signal.Length == 0
            ? new { idToken, adultConfirmed = adult, termsVersion = terms }
            : new { idToken, adultConfirmed = adult, termsVersion = terms, deviceSignal = signal };
        return await PostWithIntegrityAsync("/v1/auth/google", body, deviceId, ct);
    }

    public static string SignalFor(string deviceId) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(deviceId)))[..16];

    public async Task<TokenResponse> SignInAsync(string subject, string deviceId, CancellationToken ct, string? email = null, string? deviceSignal = null)
    {
        var nonce = await GetNonceAsync(ct);
        using var response = await SignInRawAsync(TestGoogle.IdToken(subject, nonce, email), deviceId, ct, deviceSignal: deviceSignal);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(Json, ct))!;
    }

    public async Task<HttpResponseMessage> RefreshAsync(string refreshToken, string deviceId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/v1/auth/refresh", UriKind.Relative))
        {
            Content = JsonContent.Create(new { refreshToken }),
        };
        request.Headers.Add("X-Device-Id", deviceId);
        return await http.SendAsync(request, ct);
    }

    public async Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string path, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await http.SendAsync(request, ct);
    }

    public async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string path, object body, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await http.SendAsync(request, ct);
    }

    public static readonly string[] AllConsentTypes = ["screen_capture", "ai_processing", "cross_border_transfer"];

    /// <summary>Öneri uçlarının istediği KVKK rızaları (ADR-048), güncel sürümle.</summary>
    public async Task GrantConsentsAsync(string accessToken, CancellationToken ct)
    {
        using var response = await SendJsonAsync(HttpMethod.Post, "/v1/me/consents",
            new { version = "capture-2026-11", types = AllConsentTypes }, accessToken, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<HttpResponseMessage> PatchJsonAsync(string path, object body, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, new Uri(path, UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await http.SendAsync(request, ct);
    }

    public Task<HttpResponseMessage> PatchRawAsync(string path, string json, string accessToken, CancellationToken ct) =>
        SendRawAsync(HttpMethod.Patch, path, json, accessToken, ct);

    public async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, string json, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await http.SendAsync(request, ct);
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct) =>
        (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;

    public static async Task<string?> ProblemCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
