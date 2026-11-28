package ai.copcatan.overlay.session

import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow

/** JS'ten gelen arayüz tercihleri; açık panel anında yeniden çizilir (§10: yeniden başlatma yok). */
object OverlaySettings {
  val SUPPORTED_LANGUAGES = setOf("tr", "en")
  val SUPPORTED_THEMES = setOf("system", "light", "dark")

  val language = MutableStateFlow("en")
  val theme = MutableStateFlow("system")
  val detectMessageLanguage = MutableStateFlow(false)

  /** Sunucudaki mesaj hakkı bakiyesi (yalnızca gösterim; karar sunucuda). null = henüz bilinmiyor. */
  val credits = MutableStateFlow<Int?>(null)

  private val creditRequests = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
  val creditsRequested: SharedFlow<Unit> = creditRequests.asSharedFlow()

  /** JS'ten bakiyeyi yeniden okumasını ister (panel açılışı, başarılı üretim). */
  fun requestCredits() {
    creditRequests.tryEmit(Unit)
  }
}

enum class SessionEndReason(val wire: String) {
  USER("user"),
  SYSTEM("system"),
  IDLE("idle"),
  ERROR("error"),
}

data class SessionStatus(val active: Boolean, val endReason: SessionEndReason? = null)

/** Servis ↔ modül durum kanalı (aynı süreç). */
object SessionBus {
  private val mutable = MutableStateFlow(SessionStatus(active = false))
  val status: StateFlow<SessionStatus> = mutable.asStateFlow()

  fun started() {
    mutable.value = SessionStatus(active = true)
  }

  fun ended(reason: SessionEndReason) {
    mutable.value = SessionStatus(active = false, endReason = reason)
  }
}

/**
 * Overlay'in API erişimi için kısa ömürlü access token (ADR-030). JS oturum katmanı token'ı yalnızca belleğe
 * iter; native taraf diske yazmaz, refresh token görmez. Süresi dolunca JS'ten yenileme ister.
 */
object OverlayAuth {
  private const val REFRESH_MARGIN_MS = 30_000L

  @Volatile private var token: String? = null

  @Volatile private var expiresAtMs: Long = 0

  private val refreshRequests = MutableSharedFlow<Unit>(extraBufferCapacity = 1)
  val refreshRequested: SharedFlow<Unit> = refreshRequests.asSharedFlow()

  fun set(accessToken: String?, expiresAt: Long) {
    token = accessToken
    expiresAtMs = if (accessToken == null) 0 else expiresAt
  }

  /** Sunucu 401 döndü: token taze görünse de bir sonraki [current] yenileme ister. */
  fun invalidate() {
    expiresAtMs = 0
  }

  /** Taze token ya da null; null ise JS'ten yenileme istenir. */
  fun current(nowMs: Long = System.currentTimeMillis()): String? {
    val value = token
    if (value != null && nowMs < expiresAtMs - REFRESH_MARGIN_MS) return value
    refreshRequests.tryEmit(Unit)
    return null
  }

  override fun toString(): String = "OverlayAuth(hasToken=${token != null})"
}
