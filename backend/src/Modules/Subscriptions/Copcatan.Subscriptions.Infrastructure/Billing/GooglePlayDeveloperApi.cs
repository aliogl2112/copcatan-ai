using System.Net;
using Copcatan.Subscriptions.Application;
using Google;
using Google.Apis.AndroidPublisher.v3;
using Google.Apis.AndroidPublisher.v3.Data;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Copcatan.Subscriptions.Infrastructure.Billing;

/// <summary>
/// <c>purchases.subscriptionsv2.get</c> ve <c>purchases.subscriptions.acknowledge</c>. Hata metni token içerebilir;
/// yalnızca HTTP durum kodu loglanır.
/// </summary>
internal sealed partial class GooglePlayDeveloperApi(IOptionsMonitor<SubscriptionOptions> options, ILogger<GooglePlayDeveloperApi> logger)
    : IPlayDeveloperApi, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AndroidPublisherService? _service;

    public async Task<PlaySubscription?> GetSubscriptionAsync(string purchaseToken, CancellationToken cancellationToken)
    {
        var service = await GetServiceAsync(cancellationToken).ConfigureAwait(false);
        SubscriptionPurchaseV2 purchase;
        try
        {
            purchase = await service.Purchases.Subscriptionsv2.Get(options.CurrentValue.PackageName, purchaseToken)
                .ExecuteAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            LogRejected(logger, (int)ex.HttpStatusCode);
            return null;
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            throw Unavailable(ex);
        }

        var item = purchase.LineItems?.FirstOrDefault();
        return new PlaySubscription(
            MapState(purchase.SubscriptionState),
            item?.ProductId,
            item?.OfferDetails?.BasePlanId,
            purchase.StartTimeDateTimeOffset,
            item?.ExpiryTimeDateTimeOffset,
            item?.AutoRenewingPlan?.AutoRenewEnabled == true,
            item?.OfferPhase?.FreeTrial is not null,
            purchase.AcknowledgementState == "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED",
            purchase.LinkedPurchaseToken,
            purchase.ExternalAccountIdentifiers?.ObfuscatedExternalAccountId,
            purchase.TestPurchase is not null);
    }

    public async Task<bool> AcknowledgeAsync(string productId, string purchaseToken, CancellationToken cancellationToken)
    {
        var service = await GetServiceAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await service.Purchases.Subscriptions
                .Acknowledge(new SubscriptionPurchasesAcknowledgeRequest(), options.CurrentValue.PackageName, productId, purchaseToken)
                .ExecuteAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (IsTransient(ex, cancellationToken))
        {
            throw Unavailable(ex);
        }
        catch (GoogleApiException ex)
        {
            // Kalıcı ret (ör. zaten onaylanmış): çağıran durumu yeniden okur.
            LogRejected(logger, (int)ex.HttpStatusCode);
            return false;
        }
    }

    public void Dispose()
    {
        _service?.Dispose();
        _gate.Dispose();
    }

    internal static PlaySubscriptionState MapState(string? state) => state switch
    {
        "SUBSCRIPTION_STATE_PENDING" => PlaySubscriptionState.Pending,
        "SUBSCRIPTION_STATE_ACTIVE" => PlaySubscriptionState.Active,
        "SUBSCRIPTION_STATE_PAUSED" => PlaySubscriptionState.Paused,
        "SUBSCRIPTION_STATE_IN_GRACE_PERIOD" => PlaySubscriptionState.InGracePeriod,
        "SUBSCRIPTION_STATE_ON_HOLD" => PlaySubscriptionState.OnHold,
        "SUBSCRIPTION_STATE_CANCELED" => PlaySubscriptionState.Canceled,
        "SUBSCRIPTION_STATE_EXPIRED" => PlaySubscriptionState.Expired,
        "SUBSCRIPTION_STATE_PENDING_PURCHASE_CANCELED" => PlaySubscriptionState.PendingPurchaseCanceled,
        _ => PlaySubscriptionState.Unspecified,
    };

    private static bool IsTransient(Exception ex, CancellationToken cancellationToken) => ex switch
    {
        GoogleApiException g => g.HttpStatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            || (int)g.HttpStatusCode >= 500,
        HttpRequestException => true,
        TaskCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };

    private static PlayApiUnavailableException Unavailable(Exception ex) =>
        new("Play Developer API'ye ulaşılamadı.", ex is GoogleApiException ? new InvalidOperationException(ex.GetType().Name) : ex);

    private async Task<AndroidPublisherService> GetServiceAsync(CancellationToken cancellationToken)
    {
        if (_service is not null)
        {
            return _service;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_service is null)
            {
                GoogleCredential credential;
                try
                {
                    var json = options.CurrentValue.ServiceAccountJson;
                    credential = string.IsNullOrWhiteSpace(json)
                        ? await GoogleCredential.GetApplicationDefaultAsync(cancellationToken).ConfigureAwait(false)
                        : CredentialFactory.FromJson<ServiceAccountCredential>(json).ToGoogleCredential();
                }
                catch (InvalidOperationException ex)
                {
                    throw new PlayApiUnavailableException("Play Developer API kimlik bilgisi yok.", ex);
                }

                _service = new AndroidPublisherService(new BaseClientService.Initializer
                {
                    HttpClientInitializer = credential.CreateScoped(AndroidPublisherService.Scope.Androidpublisher),
                    ApplicationName = "copcatan-api",
                });
            }

            return _service;
        }
        finally
        {
            _gate.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Play Developer API isteği reddetti (HTTP {Status})")]
    private static partial void LogRejected(ILogger logger, int status);
}
