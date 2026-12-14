package ai.copcatan.overlay.api

import ai.copcatan.overlay.session.OverlayAuth
import java.io.ByteArrayOutputStream
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import org.json.JSONObject

/** JS'ten gelen API ayarı (ADR-053). Sır içermez: imza anahtarı genel anahtardır, cihaz kimliği kurulum kimliğidir. */
data class ApiConfig(val baseUrl: String, val deviceId: String, val signingKey: String?)

/** Play Integrity token isteği: native yalnızca istek özetini JS'e verir, görüntü köprüye girmez. */
data class IntegrityRequest(val id: String, val requestHash: String)

/**
 * Overlay API köprüsü. Play Integrity SDK'sı native'e eklenmez (yeni bağımlılık yok): JS'teki `@expo/app-integrity`
 * özet için token üretir ve [resolveIntegrity] ile döner. Yerel geliştirmede Integrity kapalıysa token null gelir.
 */
object OverlayApi {
  @Volatile var config: ApiConfig? = null

  private val requests = MutableSharedFlow<IntegrityRequest>(extraBufferCapacity = 4)
  val integrityRequested: SharedFlow<IntegrityRequest> = requests.asSharedFlow()
  private val pending = ConcurrentHashMap<String, CompletableDeferred<Result<String?>>>()

  fun resolveIntegrity(id: String, token: String?, ok: Boolean) {
    pending.remove(id)?.complete(if (ok) Result.success(token) else Result.failure(IllegalStateException("integrity")))
  }

  /** Başarısızlık veya zaman aşımında null değil hata döner; çağıran isteği göndermez. */
  internal suspend fun integrityToken(requestHash: String, timeoutMs: Long = 15_000): Result<String?> {
    val id = UUID.randomUUID().toString()
    val deferred = CompletableDeferred<Result<String?>>()
    pending[id] = deferred
    if (!requests.tryEmit(IntegrityRequest(id, requestHash))) {
      pending.remove(id)
      return Result.failure(IllegalStateException("integrity"))
    }
    return withTimeoutOrNull(timeoutMs) { deferred.await() }
      ?: Result.failure<String?>(IllegalStateException("integrity_timeout")).also { pending.remove(id) }
  }
}

internal class HttpResponse(val status: Int, val body: ByteArray) {
  fun json(): JSONObject? = runCatching { JSONObject(body.toString(Charsets.UTF_8)) }.getOrNull()

  /** RFC 7807 `code` alanı (ApiProblem). */
  fun problemCode(): String? = json()?.optString("code")?.takeIf { it.isNotEmpty() }
}

internal fun interface HttpTransport {
  fun send(method: String, url: String, headers: Map<String, String>, body: ByteArray?): HttpResponse
}

/** Gövde belleğe okunur, diske yazılmaz; loglanmaz. */
internal object UrlConnectionTransport : HttpTransport {
  override fun send(method: String, url: String, headers: Map<String, String>, body: ByteArray?): HttpResponse {
    val connection = URL(url).openConnection() as HttpURLConnection
    try {
      connection.requestMethod = method
      connection.connectTimeout = 10_000
      connection.readTimeout = 45_000
      connection.useCaches = false
      headers.forEach(connection::setRequestProperty)
      if (body != null) {
        connection.doOutput = true
        connection.setFixedLengthStreamingMode(body.size)
        connection.outputStream.use { it.write(body) }
      }
      val status = connection.responseCode
      val stream = if (status >= 400) connection.errorStream else connection.inputStream
      val bytes = stream?.use { input ->
        ByteArrayOutputStream().also { out -> input.copyTo(out) }.toByteArray()
      } ?: ByteArray(0)
      return HttpResponse(status, bytes)
    } finally {
      connection.disconnect()
    }
  }
}

/** Sonuç: açılmış yanıt düz metni veya HTTP hatası (durum + problem kodu). */
internal sealed interface ApiResult {
  class Ok(val body: ByteArray) : ApiResult

  data class Error(val status: Int, val code: String?) : ApiResult
}

/**
 * `/v1/suggestions` istemcisi (ADR-053): access token (OverlayAuth), imzası doğrulanmış zarf anahtarı, zarf, istek
 * özeti + Play Integrity, `X-Device-Id`. 401'de token yenilenip, zarf anahtarı hatasında anahtar tazelenip bir kez
 * yeniden denenir (her denemede yeni zarf ve yeni Integrity token'ı; sunucu ikisini de tek kullanımlık sayar).
 */
internal class ApiClient(
  private val config: () -> ApiConfig?,
  private val requireSignedKey: Boolean,
  private val transport: HttpTransport = UrlConnectionTransport,
  private val accessToken: suspend () -> String? = ::awaitAccessToken,
  private val integrity: suspend (String) -> Result<String?> = { OverlayApi.integrityToken(it) },
  private val nowMs: () -> Long = System::currentTimeMillis,
) {
  private var cachedKey: EnvelopeKey? = null

  /** Sunucu saati - cihaz saati (ms). Saati elle kaydırılmış cihazda zarf "eski" sayılmasın diye (ADR-063). */
  private var clockOffsetMs = 0L

  private fun now() = nowMs() + clockOffsetMs

  suspend fun sealedPost(path: String, plaintext: ByteArray): ApiResult = withContext(Dispatchers.IO) {
    val first = attempt(path, plaintext)
    val retry = first is ApiResult.Error &&
      (first.status == 401 || first.code == "envelope_unknown_key" || first.code == "envelope_stale")
    if (!retry) return@withContext first
    if ((first as ApiResult.Error).status == 401) OverlayAuth.invalidate()
    cachedKey = null
    attempt(path, plaintext)
  }

  suspend fun jsonPost(path: String, body: JSONObject): ApiResult = withContext(Dispatchers.IO) {
    val cfg = config() ?: return@withContext ApiResult.Error(0, "not_configured")
    val token = accessToken() ?: return@withContext ApiResult.Error(401, null)
    val response = send(cfg, "POST", path, headers(cfg, token), body.toString().toByteArray(Charsets.UTF_8))
    if (response.status in 200..299) ApiResult.Ok(response.body) else ApiResult.Error(response.status, response.problemCode())
  }

  private suspend fun attempt(path: String, plaintext: ByteArray): ApiResult {
    val cfg = config() ?: return ApiResult.Error(0, "not_configured")
    val token = accessToken() ?: return ApiResult.Error(401, null)
    val key = envelopeKey(cfg, token) ?: return ApiResult.Error(0, "envelope_key")
    val (sealed, session) = EnvelopeCipher.seal(key.publicKey, key.kid, plaintext, "POST", path, now())
    session.use {
      val body = JSONObject()
        .put("v", EnvelopeCipher.VERSION).put("kid", sealed.kid).put("epk", sealed.epk).put("rid", sealed.rid)
        .put("ts", sealed.ts).put("iv", sealed.iv).put("ct", sealed.ct)
        .toString().toByteArray(Charsets.UTF_8)
      val headers = headers(cfg, token)
      val integrityToken = integrity(requestHash("POST", path, cfg.deviceId, body)).getOrElse {
        return ApiResult.Error(0, "integrity_unavailable")
      }
      if (integrityToken != null) headers["X-Play-Integrity"] = integrityToken
      val response = send(cfg, "POST", path, headers, body)
      if (response.status != 200) return ApiResult.Error(response.status, response.problemCode())
      val envelope = response.json() ?: return ApiResult.Error(response.status, "envelope_invalid")
      return runCatching {
        ApiResult.Ok(it.open(envelope.getString("rid"), envelope.getLong("ts"), envelope.getString("iv"), envelope.getString("ct")))
      }.getOrElse { ApiResult.Error(response.status, "envelope_invalid") }
    }
  }

  /** Anahtar süresi dolana kadar bellekte; release'te sabitlenmiş imza anahtarıyla doğrulanmayan anahtar kullanılmaz. */
  private fun envelopeKey(cfg: ApiConfig, token: String): EnvelopeKey? {
    cachedKey?.takeIf { it.expiresAt * 1000 - 60_000 > now() }?.let { return it }
    val sentAt = nowMs()
    val response = send(cfg, "GET", "/v1/suggestions/envelope-key", headers(cfg, token), null)
    val json = response.json()?.takeIf { response.status == 200 } ?: return null
    val serverTime = json.optLong("server_time")
    if (serverTime > 0) clockOffsetMs = serverTime - (sentAt + nowMs()) / 2
    val key = EnvelopeKey(
      json.optString("kid"), json.optString("public_key"), json.optLong("expires_at"), json.optString("signature"),
    )
    val signingKey = cfg.signingKey
    val trusted = if (signingKey != null) EnvelopeCipher.verifyKey(key, signingKey) else !requireSignedKey
    return key.takeIf { trusted && it.kid.isNotEmpty() && it.publicKey.isNotEmpty() }?.also { cachedKey = it }
  }

  private fun headers(cfg: ApiConfig, token: String) = mutableMapOf(
    "Authorization" to "Bearer $token",
    "X-Device-Id" to cfg.deviceId,
    "Content-Type" to "application/json",
    "Accept" to "application/json",
  )

  private fun send(cfg: ApiConfig, method: String, path: String, headers: Map<String, String>, body: ByteArray?) =
    runCatching { transport.send(method, cfg.baseUrl.trimEnd('/') + path, headers, body) }
      .getOrElse { HttpResponse(0, ByteArray(0)) }

  companion object {
    /** Sunucu `RequestHash.Compute` ile aynı: base64url(SHA-256("{METHOD}\n{path}\n{deviceId}\n" + gövde)). */
    fun requestHash(method: String, path: String, deviceId: String, body: ByteArray): String {
      val digest = MessageDigest.getInstance("SHA-256")
      digest.update("${method.uppercase()}\n$path\n$deviceId\n".toByteArray(Charsets.UTF_8))
      digest.update(body)
      return B64.encode(digest.digest())
    }

    /** Süresi dolmuşsa OverlayAuth JS'ten yenileme ister; yeni token en fazla 10 sn beklenir. */
    suspend fun awaitAccessToken(): String? {
      repeat(40) {
        OverlayAuth.current()?.let { return it }
        delay(250)
      }
      return null
    }
  }
}
