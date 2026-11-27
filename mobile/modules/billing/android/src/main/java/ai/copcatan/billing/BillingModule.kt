package ai.copcatan.billing

import android.annotation.SuppressLint
import android.provider.Settings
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
 * Google Play Billing Library 9.1.0, tüketilebilir mesaj hakkı paketleri (PRODUCT_PROMPT §7, ADR-036, ADR-038).
 * Fiyatlar yalnızca `ProductDetails`'ten okunur, uygulamada üretilmez. Consume ve onay istemcide yapılmaz: token sunucuya
 * gider, sunucu Play Developer API ile doğrular, hakkı deftere yazar ve consume eder. Kart bilgisi Play'in kendi sayfasında
 * kalır. Token loglanmaz.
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

    /**
     * Uygulamaya özgü Android ID (reklam kimliği değil; yeniden kurulumda değişmez). Yalnızca dolandırıcılık önleme için
     * girişte sunucuya gider, sunucu yalnızca blind index tutar (ADR-038, Data Safety beyanı).
     */
    @SuppressLint("HardwareIds")
    Function("getAndroidId") {
      val context = appContext.reactContext ?: return@Function null
      Settings.Secure.getString(context.contentResolver, Settings.Secure.ANDROID_ID)
    }

    AsyncFunction("getProductsAsync") { productIds: List<String>, promise: Promise ->
      withClient(promise) { billing ->
        val products = productIds.map {
          QueryProductDetailsParams.Product.newBuilder().setProductId(it).setProductType(BillingClient.ProductType.INAPP).build()
        }
        val params = QueryProductDetailsParams.newBuilder().setProductList(products).build()
        billing.queryProductDetailsAsync(params) { result, details ->
          if (result.responseCode != BillingResponseCode.OK) {
            promise.reject(BillingException(codeOf(result.responseCode), "Ürün bilgisi alınamadı"))
            return@queryProductDetailsAsync
          }
          val list = details.productDetailsList
          list.forEach { productDetails[it.productId] = it }
          promise.resolve(list.mapNotNull(::productToMap))
        }
      }
    }

    AsyncFunction("purchaseAsync") { productId: String, obfuscatedAccountId: String, promise: Promise ->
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
        val productParams = BillingFlowParams.ProductDetailsParams.newBuilder().setProductDetails(details)
        details.oneTimePurchaseOfferDetails?.offerToken?.let { productParams.setOfferToken(it) }
        val flow = BillingFlowParams.newBuilder()
          .setProductDetailsParamsList(listOf(productParams.build()))
          .setObfuscatedAccountId(obfuscatedAccountId)
          .build()
        pendingPurchase = promise
        val launch = billing.launchBillingFlow(activity, flow)
        if (launch.responseCode != BillingResponseCode.OK) {
          pendingPurchase = null
          promise.resolve(mapOf("status" to statusOf(launch.responseCode), "purchases" to emptyList<Map<String, Any?>>()))
        }
      }
    }

    /** Henüz consume edilmemiş satın alımlar (sunucu doğrulaması yarım kaldıysa); geri yükleme için. */
    AsyncFunction("queryUnconsumedPurchasesAsync") { promise: Promise ->
      withClient(promise) { billing ->
        val params = QueryPurchasesParams.newBuilder().setProductType(BillingClient.ProductType.INAPP).build()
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
    )

    fun productToMap(details: ProductDetails): Map<String, Any?>? {
      val offer = details.oneTimePurchaseOfferDetails ?: return null
      return mapOf(
        "productId" to details.productId,
        "formattedPrice" to offer.formattedPrice,
        "priceAmountMicros" to offer.priceAmountMicros.toDouble(),
        "priceCurrencyCode" to offer.priceCurrencyCode,
      )
    }
  }
}

internal class BillingException(code: String, message: String) : CodedException(code, message, null)
