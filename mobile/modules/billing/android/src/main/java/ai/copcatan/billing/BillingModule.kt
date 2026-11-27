package ai.copcatan.billing

import com.android.billingclient.api.BillingClient
import com.android.billingclient.api.BillingClient.BillingResponseCode
import com.android.billingclient.api.BillingClientStateListener
import com.android.billingclient.api.BillingFlowParams
import com.android.billingclient.api.BillingResult
import com.android.billingclient.api.PendingPurchasesParams
import com.android.billingclient.api.ProductDetails
import com.android.billingclient.api.Purchase
import com.android.billingclient.api.PurchasesUpdatedListener
import com.android.billingclient.api.QueryProductDetailsParams
import com.android.billingclient.api.QueryPurchasesParams
import expo.modules.kotlin.Promise
import expo.modules.kotlin.exception.CodedException
import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition

/**
 * Google Play Billing Library 9.1.0 (PRODUCT_PROMPT §7, ADR-036). Fiyatlar yalnızca `ProductDetails`'ten okunur,
 * uygulamada üretilmez. Acknowledge istemcide yapılmaz: token sunucuya gider, sunucu Play Developer API ile doğrular
 * ve onaylar. Kart bilgisi Play'in kendi sayfasında kalır; bu modül görmez. Token loglanmaz.
 */
class BillingModule : Module() {
  private var client: BillingClient? = null
  private val productDetails = mutableMapOf<String, ProductDetails>()
  private var pendingPurchase: Promise? = null

  private val purchasesListener = PurchasesUpdatedListener { result, purchases ->
    val pending = pendingPurchase
    pendingPurchase = null
    val payload = mapOf("status" to statusOf(result.responseCode), "purchases" to (purchases ?: emptyList()).map(::toMap))
    if (pending != null) {
      pending.resolve(payload)
    } else {
      // Akış dışı güncelleme (ör. bekleyen ödeme tamamlandı): JS sunucuya doğrulatır.
      sendEvent(EVENT_PURCHASES_UPDATED, payload)
    }
  }

  override fun definition() = ModuleDefinition {
    Name("CopcatanBilling")
    Events(EVENT_PURCHASES_UPDATED)

    AsyncFunction("getPlansAsync") { productId: String, promise: Promise ->
      withClient(promise) { billing ->
        val product = QueryProductDetailsParams.Product.newBuilder()
          .setProductId(productId)
          .setProductType(BillingClient.ProductType.SUBS)
          .build()
        val params = QueryProductDetailsParams.newBuilder().setProductList(listOf(product)).build()
        billing.queryProductDetailsAsync(params) { result, details ->
          if (result.responseCode != BillingResponseCode.OK) {
            promise.reject(BillingException(codeOf(result.responseCode), "Ürün bilgisi alınamadı"))
            return@queryProductDetailsAsync
          }
          val found = details.productDetailsList.firstOrNull { it.productId == productId }
          if (found == null) {
            promise.reject(BillingException(PRODUCT_NOT_FOUND, "Ürün bulunamadı"))
            return@queryProductDetailsAsync
          }
          productDetails[productId] = found
          promise.resolve((found.subscriptionOfferDetails ?: emptyList()).map(::offerToMap))
        }
      }
    }

    AsyncFunction("purchaseAsync") { productId: String, offerToken: String, obfuscatedAccountId: String, oldPurchaseToken: String?, promise: Promise ->
      val activity = appContext.currentActivity
      val details = productDetails[productId]
      if (activity == null || details == null) {
        promise.reject(BillingException(UNAVAILABLE, "Etkin activity veya ürün bilgisi yok"))
        return@AsyncFunction
      }
      if (pendingPurchase != null) {
        promise.reject(BillingException(BUSY, "Satın alma akışı zaten açık"))
        return@AsyncFunction
      }
      withClient(promise) { billing ->
        val productParams = BillingFlowParams.ProductDetailsParams.newBuilder()
          .setProductDetails(details)
          .setOfferToken(offerToken)
          .build()
        val flow = BillingFlowParams.newBuilder()
          .setProductDetailsParamsList(listOf(productParams))
          .setObfuscatedAccountId(obfuscatedAccountId)
        if (!oldPurchaseToken.isNullOrEmpty()) {
          // Plan değişikliği: yeni token eskisini linkedPurchaseToken ile devralır; sunucu eski kaydı kapatır.
          flow.setSubscriptionUpdateParams(
            BillingFlowParams.SubscriptionUpdateParams.newBuilder()
              .setOldPurchaseToken(oldPurchaseToken)
              .setSubscriptionReplacementMode(BillingFlowParams.SubscriptionUpdateParams.ReplacementMode.WITH_TIME_PRORATION)
              .build(),
          )
        }
        pendingPurchase = promise
        val launch = billing.launchBillingFlow(activity, flow.build())
        if (launch.responseCode != BillingResponseCode.OK) {
          pendingPurchase = null
          promise.resolve(mapOf("status" to statusOf(launch.responseCode), "purchases" to emptyList<Map<String, Any?>>()))
        }
      }
    }

    AsyncFunction("queryActivePurchasesAsync") { promise: Promise ->
      withClient(promise) { billing ->
        val params = QueryPurchasesParams.newBuilder().setProductType(BillingClient.ProductType.SUBS).build()
        billing.queryPurchasesAsync(params) { result, purchases ->
          if (result.responseCode == BillingResponseCode.OK) {
            promise.resolve(purchases.map(::toMap))
          } else {
            promise.reject(BillingException(codeOf(result.responseCode), "Satın alımlar okunamadı"))
          }
        }
      }
    }

    OnDestroy {
      client?.endConnection()
      client = null
    }
  }

  private fun withClient(promise: Promise, block: (BillingClient) -> Unit) {
    val existing = client
    if (existing != null && existing.isReady) {
      block(existing)
      return
    }
    val context = appContext.reactContext
    if (context == null) {
      promise.reject(BillingException(UNAVAILABLE, "Bağlam yok"))
      return
    }
    val billing = existing ?: BillingClient.newBuilder(context)
      .setListener(purchasesListener)
      .enablePendingPurchases(PendingPurchasesParams.newBuilder().enableOneTimeProducts().build())
      .enableAutoServiceReconnection()
      .build()
      .also { client = it }
    billing.startConnection(object : BillingClientStateListener {
      override fun onBillingSetupFinished(result: BillingResult) {
        if (result.responseCode == BillingResponseCode.OK) {
          block(billing)
        } else {
          promise.reject(BillingException(codeOf(result.responseCode), "Play Billing bağlantısı kurulamadı"))
        }
      }

      override fun onBillingServiceDisconnected() {
        // Otomatik yeniden bağlanma açık; sıradaki çağrı yeniden dener.
      }
    })
  }

  companion object {
    const val EVENT_PURCHASES_UPDATED = "onPurchasesUpdated"
    const val UNAVAILABLE = "ERR_BILLING_UNAVAILABLE"
    const val PRODUCT_NOT_FOUND = "ERR_BILLING_PRODUCT_NOT_FOUND"
    const val BUSY = "ERR_BILLING_BUSY"
    const val NETWORK = "ERR_BILLING_NETWORK"
    const val FAILED = "ERR_BILLING_FAILED"

    fun codeOf(responseCode: Int): String = when (responseCode) {
      BillingResponseCode.BILLING_UNAVAILABLE,
      BillingResponseCode.SERVICE_UNAVAILABLE,
      BillingResponseCode.SERVICE_DISCONNECTED,
      BillingResponseCode.FEATURE_NOT_SUPPORTED -> UNAVAILABLE
      BillingResponseCode.NETWORK_ERROR -> NETWORK
      BillingResponseCode.ITEM_UNAVAILABLE -> PRODUCT_NOT_FOUND
      else -> FAILED
    }

    fun statusOf(responseCode: Int): String = when (responseCode) {
      BillingResponseCode.OK -> "ok"
      BillingResponseCode.USER_CANCELED -> "canceled"
      BillingResponseCode.ITEM_ALREADY_OWNED -> "alreadyOwned"
      BillingResponseCode.NETWORK_ERROR -> "network"
      BillingResponseCode.BILLING_UNAVAILABLE,
      BillingResponseCode.SERVICE_UNAVAILABLE,
      BillingResponseCode.SERVICE_DISCONNECTED -> "unavailable"
      else -> "error"
    }

    fun toMap(purchase: Purchase): Map<String, Any?> = mapOf(
      "purchaseToken" to purchase.purchaseToken,
      "products" to purchase.products,
      "state" to when (purchase.purchaseState) {
        Purchase.PurchaseState.PURCHASED -> "purchased"
        Purchase.PurchaseState.PENDING -> "pending"
        else -> "unknown"
      },
      "acknowledged" to purchase.isAcknowledged,
      "autoRenewing" to purchase.isAutoRenewing,
    )

    fun offerToMap(offer: ProductDetails.SubscriptionOfferDetails): Map<String, Any?> = mapOf(
      "basePlanId" to offer.basePlanId,
      "offerId" to offer.offerId,
      "offerToken" to offer.offerToken,
      "pricingPhases" to offer.pricingPhases.pricingPhaseList.map { phase ->
        mapOf(
          "formattedPrice" to phase.formattedPrice,
          "priceAmountMicros" to phase.priceAmountMicros.toDouble(),
          "priceCurrencyCode" to phase.priceCurrencyCode,
          "billingPeriod" to phase.billingPeriod,
          "billingCycleCount" to phase.billingCycleCount,
          "recurrenceMode" to phase.recurrenceMode,
        )
      },
    )
  }
}

internal class BillingException(code: String, message: String) : CodedException(code, message, null)
