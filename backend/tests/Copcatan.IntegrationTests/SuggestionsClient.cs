using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Copcatan.BuildingBlocks.Security.Envelope;
using Copcatan.BuildingBlocks.Security.Integrity;
using Copcatan.Subscriptions.Domain;
using Copcatan.Subscriptions.Infrastructure.Persistence;
using Copcatan.Suggestions.Infrastructure.Endpoints;
using Microsoft.Extensions.DependencyInjection;

namespace Copcatan.IntegrationTests;

/// <summary>
/// Mobil istemcinin öneri akışını taklit eder: giriş → imzalı zarf anahtarı → zarf (ECDH + AES-GCM) → Play Integrity
/// özetli istek → yanıt zarfını açma.
/// </summary>
public sealed class SuggestionsClient
{
    private readonly ApiFactory _factory;
    private EnvelopePublicKey? _key;

    private SuggestionsClient(ApiFactory factory, HttpClient http, string deviceId, string accessToken, Guid userId)
    {
        _factory = factory;
        Http = http;
        DeviceId = deviceId;
        AccessToken = accessToken;
        UserId = userId;
    }

    public HttpClient Http { get; }

    public string DeviceId { get; }

    public string AccessToken { get; }

    public Guid UserId { get; }

    public static async Task<SuggestionsClient> CreateAsync(ApiFactory factory, CancellationToken ct, bool premium = true)
    {
        var http = factory.CreateClient();
        var deviceId = AuthClient.NewDeviceId();
        var tokens = await new AuthClient(http).SignInAsync(AuthClient.NewSubject(), deviceId, ct);
        var client = new SuggestionsClient(factory, http, deviceId, tokens.AccessToken, tokens.UserId);
        if (premium)
        {
            await client.GrantPremiumAsync(ct);
        }

        return client;
    }

    public static byte[] Png(string marker = "")
    {
        var data = new byte[33 + marker.Length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(data, 0);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), 1080);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), 2400);
        Encoding.ASCII.GetBytes(marker).CopyTo(data, 33);
        return data;
    }

    public async Task GrantPremiumAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SubscriptionsDbContext>();
        var now = DateTimeOffset.UtcNow;
        var subscription = Subscription.Start(UserId, "cop_premium", RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(40), 1, now.AddDays(-1));
        subscription.Apply(SubscriptionState.InTrial, "monthly", true, now.AddDays(6), true, e => e.AddMonths(-1), now);
        db.Subscriptions.Add(subscription);
        await db.SaveChangesAsync(ct);
    }

    public async Task<EnvelopePublicKey> EnvelopeKeyAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(SuggestionsEndpoints.EnvelopeKeyPath, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await Http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<EnvelopePublicKey>(EnvelopeService.Json, ct))!;
    }

    public async Task<(byte[] Body, ClientEnvelopeSession Session)> SealAsync(string path, byte[] plaintext, CancellationToken ct, DateTimeOffset? at = null)
    {
        _key ??= await EnvelopeKeyAsync(ct);
        var (envelope, session) = EnvelopeCrypto.SealRequest(_key.PublicKey, _key.Kid, plaintext, "POST", path, at ?? DateTimeOffset.UtcNow);
        return (JsonSerializer.SerializeToUtf8Bytes(envelope, EnvelopeService.Json), session);
    }

    public async Task<HttpResponseMessage> PostRawAsync(string path, byte[] body, CancellationToken ct, string integrityMode = "ok")
    {
        var hash = RequestHash.Compute("POST", path, DeviceId, body);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        request.Headers.Add("X-Device-Id", DeviceId);
        if (integrityMode.Length > 0)
        {
            request.Headers.Add(PlayIntegritySetup.HeaderName, $"{integrityMode}:{hash}:{Guid.NewGuid():N}");
        }

        return await Http.SendAsync(request, ct);
    }

    public async Task<(HttpResponseMessage Response, T? Body)> AnalyzeAsync<T>(AnalyzeRequestHeader header, byte[] image, CancellationToken ct, string integrityMode = "ok")
        where T : class
    {
        var (body, session) = await SealAsync(SuggestionsEndpoints.AnalyzePath, AnalyzeFrame.Write(header, image), ct);
        var response = await PostRawAsync(SuggestionsEndpoints.AnalyzePath, body, ct, integrityMode);
        return (response, await OpenAsync<T>(response, session, ct));
    }

    public async Task<(HttpResponseMessage Response, T? Body)> RefineAsync<T>(object request, CancellationToken ct)
        where T : class
    {
        var (body, session) = await SealAsync(SuggestionsEndpoints.RefinePath, JsonSerializer.SerializeToUtf8Bytes(request, AnalyzeFrame.Json), ct);
        var response = await PostRawAsync(SuggestionsEndpoints.RefinePath, body, ct);
        return (response, await OpenAsync<T>(response, session, ct));
    }

    private static async Task<T?> OpenAsync<T>(HttpResponseMessage response, ClientEnvelopeSession session, CancellationToken ct)
        where T : class
    {
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var envelope = (await response.Content.ReadFromJsonAsync<EnvelopeResponse>(EnvelopeService.Json, ct))!;
        return JsonSerializer.Deserialize<T>(EnvelopeCrypto.OpenResponse(session, envelope), AnalyzeFrame.Json);
    }
}
