package ai.copcatan.overlay.session

import ai.copcatan.overlay.R
import ai.copcatan.overlay.capture.CaptureResult
import ai.copcatan.overlay.capture.ImageCropper
import ai.copcatan.overlay.capture.ScreenCapturer
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.panel.ModeStore
import ai.copcatan.overlay.source.ScreenReader
import ai.copcatan.overlay.model.Gender
import ai.copcatan.overlay.panel.PanelController
import ai.copcatan.overlay.panel.PanelState
import ai.copcatan.overlay.panel.RequestSettings
import ai.copcatan.overlay.source.SuggestionSources
import ai.copcatan.overlay.ui.localizedResources
import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.content.res.Configuration
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionManager
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.IntentCompat
import androidx.lifecycle.LifecycleService
import androidx.lifecycle.lifecycleScope
import androidx.savedstate.SavedStateRegistry
import androidx.savedstate.SavedStateRegistryController
import androidx.savedstate.SavedStateRegistryOwner
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Ekran okuma oturumu (§3): `foregroundServiceType="mediaProjection"`. Kullanıcı Başlat'ta bir kez onay verir
 * (Android 14+ izin tek kullanımlık), baloncuk açık kaldıkça yalnızca dokunuşta tek kare alınır, boşta kalınca
 * oturum kendiliğinden biter. Sistem kayıt göstergesi gizlenmez. Görüntü JS köprüsüne girmez.
 */
class CaptureSessionService : LifecycleService(), SavedStateRegistryOwner {
  private val savedStateController = SavedStateRegistryController.create(this)
  override val savedStateRegistry: SavedStateRegistry
    get() = savedStateController.savedStateRegistry

  private var projection: MediaProjection? = null
  private var capturer: ScreenCapturer? = null
  private var windows: OverlayWindows<CaptureSessionService>? = null
  private var controller: PanelController? = null
  private var idleJob: Job? = null
  private var captureThread: HandlerThread? = null
  private val systemDark = MutableStateFlow(false)

  private val projectionCallback = object : MediaProjection.Callback() {
    override fun onStop() {
      // Kullanıcı sistem göstergesinden durdurdu veya sistem izni geri aldı.
      endSession(SessionEndReason.SYSTEM)
    }
  }

  override fun onCreate() {
    savedStateController.performAttach()
    savedStateController.performRestore(null)
    super.onCreate()
    systemDark.value = isSystemDark(resources.configuration)
  }

  override fun onBind(intent: Intent): IBinder? {
    super.onBind(intent)
    return null
  }

  override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
    super.onStartCommand(intent, flags, startId)
    when (intent?.action) {
      ACTION_START -> start(intent)
      ACTION_STOP -> endSession(SessionEndReason.USER)
      else -> stopSelf()
    }
    // Sistem servisi yeniden başlatmasın: projection onayı tekrar kullanılamaz.
    return START_NOT_STICKY
  }

  override fun onConfigurationChanged(newConfig: Configuration) {
    super.onConfigurationChanged(newConfig)
    systemDark.value = isSystemDark(newConfig)
  }

  override fun onDestroy() {
    teardown()
    super.onDestroy()
  }

  private fun start(intent: Intent) {
    if (projection != null) return
    val resultCode = intent.getIntExtra(EXTRA_RESULT_CODE, Activity.RESULT_CANCELED)
    val data = IntentCompat.getParcelableExtra(intent, EXTRA_RESULT_DATA, Intent::class.java)
    // Android 14+: getMediaProjection'dan önce mediaProjection tipinde ön plana geçilmeli.
    ServiceCompat.startForeground(this, NOTIFICATION_ID, buildNotification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION)
    if (resultCode != Activity.RESULT_OK || data == null) {
      endSession(SessionEndReason.ERROR)
      return
    }
    try {
      val manager = getSystemService(MediaProjectionManager::class.java)
      val mp = manager.getMediaProjection(resultCode, data) ?: throw IllegalStateException("projection yok")
      val thread = HandlerThread("copcatan-capture").also { it.start() }
      val handler = Handler(thread.looper)
      mp.registerCallback(projectionCallback, handler)
      val screen = ScreenCapturer(this, mp, handler)
      screen.start()
      projection = mp
      capturer = screen
      captureThread = thread
    } catch (_: Exception) {
      endSession(SessionEndReason.ERROR)
      return
    }
    val panelController = PanelController(
      scope = lifecycleScope,
      source = SuggestionSources.create(this),
      capture = ::captureWithoutOverlay,
      settings = { RequestSettings(OverlaySettings.language.value, OverlaySettings.detectMessageLanguage.value) },
      modeStore = PrefsModeStore(this),
      onGenerated = OverlaySettings::requestCredits,
      screenCheck = ScreenReader::check,
      cropper = { image, rect -> withContext(Dispatchers.Default) { ImageCropper.crop(image, rect) } },
    )
    controller = panelController
    windows = OverlayWindows(this, this, panelController, systemDark) { onBubbleTap() }.also { it.showBubble() }
    lifecycleScope.launch {
      panelController.state.collectLatest { state ->
        if (state is PanelState.Hidden) windows?.hidePanel() else windows?.showPanel()
        touch()
      }
    }
    lifecycleScope.launch {
      OverlaySettings.language.collectLatest { refreshNotification() }
    }
    SessionBus.started()
    touch()
  }

  private fun onBubbleTap() {
    controller?.let {
      if (it.state.value is PanelState.Hidden) {
        // Seçenek panelinde kalan hak güncel görünsün: JS bakiyeyi sunucudan okuyup iter.
        OverlaySettings.requestCredits()
        it.open()
      } else {
        it.close()
      }
    }
    touch()
  }

  /** Paneli ve baloncuğu gizler, kompozitörün güncellenmesini bekler, tek kare alır, geri gösterir. */
  private suspend fun captureWithoutOverlay(): CaptureResult {
    val screen = capturer ?: return CaptureResult.Failed
    windows?.setCaptureHidden(true)
    return try {
      delay(HIDE_SETTLE_MS)
      screen.captureOnce()
    } finally {
      windows?.setCaptureHidden(false)
      touch()
    }
  }

  /** Boşta kalma sayacı: süre dolunca oturum biter (§3). */
  private fun touch() {
    idleJob?.cancel()
    idleJob = lifecycleScope.launch {
      delay(IDLE_TIMEOUT_MS)
      endSession(SessionEndReason.IDLE)
    }
  }

  private fun endSession(reason: SessionEndReason) {
    teardown()
    SessionBus.ended(reason)
    ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE)
    stopSelf()
  }

  private fun teardown() {
    idleJob?.cancel()
    idleJob = null
    controller?.close()
    controller = null
    windows?.removeAll()
    windows = null
    capturer?.release()
    capturer = null
    projection?.let {
      it.unregisterCallback(projectionCallback)
      it.stop()
    }
    projection = null
    captureThread?.quitSafely()
    captureThread = null
  }

  private fun refreshNotification() {
    if (projection == null) return
    getSystemService(NotificationManager::class.java).notify(NOTIFICATION_ID, buildNotification())
  }

  private fun buildNotification(): Notification {
    val res = localizedResources(this, OverlaySettings.language.value)
    val manager = getSystemService(NotificationManager::class.java)
    manager.createNotificationChannel(
      NotificationChannel(CHANNEL_ID, res.getString(R.string.overlay_notification_channel), NotificationManager.IMPORTANCE_LOW),
    )
    val stop = PendingIntent.getService(
      this,
      0,
      Intent(this, CaptureSessionService::class.java).setAction(ACTION_STOP),
      PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
    )
    val open = packageManager.getLaunchIntentForPackage(packageName)?.let {
      PendingIntent.getActivity(this, 1, it, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    }
    return NotificationCompat.Builder(this, CHANNEL_ID)
      .setSmallIcon(R.drawable.ic_overlay_notification)
      .setContentTitle(res.getString(R.string.overlay_notification_title))
      .setContentText(res.getString(R.string.overlay_notification_body))
      .setOngoing(true)
      .setOnlyAlertOnce(true)
      .setCategory(NotificationCompat.CATEGORY_SERVICE)
      .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
      .setContentIntent(open)
      .addAction(0, res.getString(R.string.overlay_notification_stop), stop)
      .build()
  }

  private fun isSystemDark(config: Configuration): Boolean =
    (config.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES

  private class PrefsModeStore(context: Context) : ModeStore {
    private val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)

    override fun load(): AnalysisMode = AnalysisMode.fromWire(prefs.getString(KEY_MODE, null)) ?: AnalysisMode.CHAT

    override fun save(mode: AnalysisMode) {
      prefs.edit().putString(KEY_MODE, mode.wire).apply()
    }

    override fun loadGenders(): Pair<Gender?, Gender?> =
      Gender.fromWire(prefs.getString(KEY_USER_GENDER, null)) to Gender.fromWire(prefs.getString(KEY_OTHER_GENDER, null))

    override fun saveGenders(user: Gender?, other: Gender?) {
      prefs.edit().putString(KEY_USER_GENDER, user?.wire).putString(KEY_OTHER_GENDER, other?.wire).apply()
    }
  }

  companion object {
    const val ACTION_START = "ai.copcatan.overlay.START"
    const val ACTION_STOP = "ai.copcatan.overlay.STOP"
    private const val EXTRA_RESULT_CODE = "resultCode"
    private const val EXTRA_RESULT_DATA = "resultData"
    private const val CHANNEL_ID = "copcatan.session"
    private const val NOTIFICATION_ID = 4107
    private const val PREFS = "copcatan.overlay"
    private const val KEY_MODE = "lastMode"
    private const val KEY_USER_GENDER = "userGender"
    private const val KEY_OTHER_GENDER = "otherGender"
    private const val HIDE_SETTLE_MS = 120L
    const val IDLE_TIMEOUT_MS = 15 * 60_000L

    fun startIntent(context: Context, resultCode: Int, data: Intent): Intent =
      Intent(context, CaptureSessionService::class.java)
        .setAction(ACTION_START)
        .putExtra(EXTRA_RESULT_CODE, resultCode)
        .putExtra(EXTRA_RESULT_DATA, data)

    fun stopIntent(context: Context): Intent = Intent(context, CaptureSessionService::class.java).setAction(ACTION_STOP)
  }
}
