using System.Collections.Concurrent;
using Copcatan.Subscriptions.Application;
using Copcatan.Subscriptions.Infrastructure.Billing;
using Microsoft.IdentityModel.Tokens;

namespace Copcatan.IntegrationTests;

/// <summary>Play Developer API yerine bellek içi tüketilebilir satın alımlar (Play Console hesabı yok; uygulamada bypass yok, yalnızca test).</summary>
public sealed class FakePlayDeveloperApi : IPlayDeveloperApi
{
    private readonly ConcurrentDictionary<string, PlayProductPurchase> _purchases = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _consumed = new(StringComparer.Ordinal);

    public bool Unavailable { get; set; }

    public bool ConsumeUnavailable { get; set; }

    public static string NewToken() => $"tok.{Guid.NewGuid():N}{Guid.NewGuid():N}";

    public bool IsConsumed(string token) => _consumed.ContainsKey(token);

    public void Set(string token, PlayProductPurchase purchase) => _purchases[token] = purchase;

    public static PlayProductPurchase Purchase(
        Guid userId, PlayProductState state = PlayProductState.Purchased, int quantity = 1, string? accountId = "", DateTimeOffset? at = null) =>
        new(state, false, quantity, accountId == string.Empty ? PurchaseTokens.AccountId(userId) : accountId, at ?? DateTimeOffset.UtcNow.AddMinutes(-1), true);

    public Task<PlayProductPurchase?> GetProductAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new PlayApiUnavailableException("test");
        }

        return Task.FromResult(_purchases.TryGetValue(purchaseToken, out var p) ? p with { Consumed = IsConsumed(purchaseToken) } : null);
    }

    public Task<bool> ConsumeAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        if (ConsumeUnavailable || Unavailable)
        {
            throw new PlayApiUnavailableException("test");
        }

        return Task.FromResult(_purchases.ContainsKey(purchaseToken) && _consumed.TryAdd(purchaseToken, true));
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
