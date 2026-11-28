package ai.copcatan.overlay

import ai.copcatan.overlay.session.CaptureSessionService
import ai.copcatan.overlay.api.ApiConfig
import ai.copcatan.overlay.api.OverlayApi
import ai.copcatan.overlay.session.OverlayAuth
import ai.copcatan.overlay.session.OverlaySettings
import ai.copcatan.overlay.session.SessionBus
import android.app.Activity
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.content.ContextCompat
import expo.modules.kotlin.Promise
import expo.modules.kotlin.exception.CodedException
import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch

/**
 * JS ↔ overlay köprüsü (Expo Modules API, JSI; New Architecture, ADR-027). Köprüden yalnızca izin/oturum durumu
 * ve tercihler geçer; ekran görüntüsü ve öneri metinleri JS'e hiç girmez (§3).
 */
class OverlayModule : Module() {
  private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
  private var pendingStart: Promise? = null

  private val context: Context
    get() = requireNotNull(appContext.reactContext) { "React context yok" }

  override fun definition() = ModuleDefinition {
    Name("CopcatanOverlay")
    Events(EVENT_SESSION, EVENT_TOKEN, EVENT_CREDITS, EVENT_INTEGRITY)

    OnCreate {
      scope.launch {
        SessionBus.status.drop(1).collect { status ->
          sendEvent(EVENT_SESSION, mapOf("active" to status.active, "reason" to status.endReason?.wire))
        }
      }
      scope.launch { OverlayAuth.refreshRequested.collect { sendEvent(EVENT_TOKEN, emptyMap<String, Any>()) } }
      scope.launch {
        OverlayApi.integrityRequested.collect {
          sendEvent(EVENT_INTEGRITY, mapOf("id" to it.id, "requestHash" to it.requestHash))
        }
      }
      scope.launch { OverlaySettings.creditsRequested.collect { sendEvent(EVENT_CREDITS, emptyMap<String, Any>()) } }
    }

    OnDestroy { scope.cancel() }

    Function("canDrawOverlays") { Settings.canDrawOverlays(context) }

    Function("isSessionActive") { SessionBus.status.value.active }

    /** Overlay izni sayfası; bazı üreticilerde (MIUI vb.) özel sayfa, yoksa uygulama ayrıntıları (§3). */
    Function("openOverlaySettings") {
      val pkg = context.packageName
      val candidates = listOf(
        Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$pkg")),
        Intent("miui.intent.action.APP_PERM_EDITOR").putExtra("extra_pkgname", pkg),
        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$pkg")),
      )
      val activity = appContext.currentActivity
      candidates.any { intent ->
        try {
          if (activity != null) activity.startActivity(intent) else context.startActivity(intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
          true
        } catch (_: ActivityNotFoundException) {
          false
        } catch (_: SecurityException) {
          false
        }
      }
    }

    /** Kullanıcının Başlat'ına karşılık: MediaProjection onayı → foreground servis → baloncuk. */
    AsyncFunction("startSessionAsync") { promise: Promise ->
      if (SessionBus.status.value.active) {
        promise.resolve(RESULT_STARTED)
        return@AsyncFunction
      }
      if (!Settings.canDrawOverlays(context)) {
        promise.reject(OverlayException(ERR_OVERLAY_PERMISSION, "Overlay izni yok"))
        return@AsyncFunction
      }
      val activity = appContext.currentActivity
      if (activity == null) {
        promise.reject(OverlayException(ERR_UNAVAILABLE, "Etkin activity yok"))
        return@AsyncFunction
      }
      if (pendingStart != null) {
        promise.reject(OverlayException(ERR_BUSY, "Onay zaten bekleniyor"))
        return@AsyncFunction
      }
      val manager = context.getSystemService(MediaProjectionManager::class.java)
      // Android 14+: tek uygulama yerine tüm ekran (baloncuk her uygulamada çalışır).
      val consent = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
        manager.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay())
      } else {
        manager.createScreenCaptureIntent()
      }
      pendingStart = promise
      activity.startActivityForResult(consent, REQUEST_PROJECTION)
    }

    OnActivityResult { _, payload ->
      if (payload.requestCode != REQUEST_PROJECTION) return@OnActivityResult
      val promise = pendingStart ?: return@OnActivityResult
      pendingStart = null
      val data = payload.data
      if (payload.resultCode == Activity.RESULT_OK && data != null) {
        ContextCompat.startForegroundService(context, CaptureSessionService.startIntent(context, payload.resultCode, data))
        promise.resolve(RESULT_STARTED)
      } else {
        promise.resolve(RESULT_CANCELED)
      }
    }

    Function("stopSession") {
      if (SessionBus.status.value.active) context.startService(CaptureSessionService.stopIntent(context))
    }

    Function("setLanguage") { language: String ->
      if (language in OverlaySettings.SUPPORTED_LANGUAGES) OverlaySettings.language.value = language
    }

    Function("setThemePreference") { theme: String ->
      if (theme in OverlaySettings.SUPPORTED_THEMES) OverlaySettings.theme.value = theme
    }

    Function("setDetectMessageLanguage") { enabled: Boolean -> OverlaySettings.detectMessageLanguage.value = enabled }

    /** Panelde gösterilen kalan hak; harcama kararı her zaman sunucuda (§7). Negatif değer borçtur. */
    Function("setCreditBalance") { balance: Int? -> OverlaySettings.credits.value = balance }

    /** Yalnızca bellekte; native taraf diske yazmaz (ADR-030). */
    // ADR-053: gerçek öneri istemcisinin ayarı; null ile kapatılır (debug önizlemeye döner, release kullanılamaz).
    Function("configureApi") { baseUrl: String?, deviceId: String?, signingKey: String? ->
      OverlayApi.config =
        if (baseUrl.isNullOrBlank() || deviceId.isNullOrBlank()) null
        else ApiConfig(baseUrl, deviceId, signingKey?.takeIf { it.isNotBlank() })
    }

    Function("resolveIntegrity") { id: String, token: String?, ok: Boolean -> OverlayApi.resolveIntegrity(id, token, ok) }

    Function("setAccessToken") { token: String?, expiresAt: Double -> OverlayAuth.set(token, expiresAt.toLong()) }
  }

  private class OverlayException(code: String, message: String) : CodedException(code, message, null)

  companion object {
    private const val REQUEST_PROJECTION = 4108
    private const val EVENT_SESSION = "onSessionChange"
    private const val EVENT_TOKEN = "onAccessTokenRequest"
    private const val EVENT_CREDITS = "onCreditsRequest"
    private const val EVENT_INTEGRITY = "onIntegrityRequest"
    private const val RESULT_STARTED = "started"
    private const val RESULT_CANCELED = "canceled"
    const val ERR_OVERLAY_PERMISSION = "ERR_OVERLAY_PERMISSION"
    const val ERR_UNAVAILABLE = "ERR_OVERLAY_UNAVAILABLE"
    const val ERR_BUSY = "ERR_OVERLAY_BUSY"
  }
}
