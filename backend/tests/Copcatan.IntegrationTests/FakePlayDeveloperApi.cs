using System.Collections.Concurrent;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.IntegrationTests;

/// <summary>Play Developer API yerine bellek içi abonelikler (Play Console hesabı yok; uygulamada bypass yok, yalnızca test).</summary>
public sealed class FakePlayDeveloperApi : IPlayDeveloperApi
{
    private readonly ConcurrentDictionary<string, PlaySubscription> _purchases = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _acknowledged = new(StringComparer.Ordinal);
    private int _getCalls;

    public bool Unavailable { get; set; }

    public bool AcknowledgeUnavailable { get; set; }

    public int GetCalls => Volatile.Read(ref _getCalls);

    public static string NewToken() => $"tok.{Guid.NewGuid():N}{Guid.NewGuid():N}";

    public bool IsAcknowledged(string token) => _acknowledged.ContainsKey(token);

    public void Set(string token, PlaySubscription purchase) => _purchases[token] = purchase;

    public static PlaySubscription Purchase(
        Guid userId,
        PlaySubscriptionState state = PlaySubscriptionState.Active,
        string basePlan = "monthly",
        bool trial = false,
        DateTimeOffset? start = null,
        DateTimeOffset? expiry = null,
        bool autoRenewing = true,
        string? linkedToken = null,
        string? accountId = "",
        string productId = "cop_premium")
    {
        var s = start ?? DateTimeOffset.UtcNow.AddMinutes(-1);
        return new PlaySubscription(state, productId, basePlan, s, expiry ?? s.AddDays(trial ? 7 : 30), autoRenewing, trial, false, linkedToken,
            accountId == string.Empty ? PurchaseTokens.AccountId(userId) : accountId, true);
    }

    public Task<PlaySubscription?> GetSubscriptionAsync(string purchaseToken, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _getCalls);
        if (Unavailable)
        {
            throw new PlayApiUnavailableException("test");
        }

        return Task.FromResult(_purchases.TryGetValue(purchaseToken, out var p) ? p with { Acknowledged = IsAcknowledged(purchaseToken) } : null);
    }

    public Task<bool> AcknowledgeAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        if (AcknowledgeUnavailable || Unavailable)
        {
            throw new PlayApiUnavailableException("test");
        }

        return Task.FromResult(_purchases.ContainsKey(purchaseToken) && _acknowledged.TryAdd(purchaseToken, true));
    }
}

/// <summary>Pub/Sub push OIDC token'ı test Google anahtarıyla imzalanır.</summary>
public sealed class TestPubSubKeyProvider : IPubSubSigningKeyProvider
{
    public const string Audience = "https://api.copcatan.test/v1/play/rtdn";
    public const string ServiceAccount = "rtdn-push@copcatan-test.iam.gserviceaccount.com";

    public Task<IReadOnlyCollection<SecurityKey>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<SecurityKey>>([TestGoogle.SigningKey]);

    public static string PushToken(string email = ServiceAccount, string audience = Audience) =>
        TestGoogle.IdToken("1234567890", null, email, true, audience);
}
