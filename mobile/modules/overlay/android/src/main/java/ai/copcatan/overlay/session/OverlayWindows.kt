package ai.copcatan.overlay.session

import ai.copcatan.overlay.R
import ai.copcatan.overlay.panel.PanelController
import ai.copcatan.overlay.panel.PanelState
import ai.copcatan.overlay.ui.BUBBLE_SIZE_DP
import ai.copcatan.overlay.ui.Bubble
import ai.copcatan.overlay.ui.OverlayTheme
import ai.copcatan.overlay.ui.PanelEffects
import ai.copcatan.overlay.ui.ResultPanel
import ai.copcatan.overlay.ui.isReduceMotion
import ai.copcatan.overlay.ui.localizedResources
import ai.copcatan.overlay.ui.resolveDark
import ai.copcatan.overlay.ui.text
import android.annotation.SuppressLint
import android.content.ActivityNotFoundException
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.graphics.PixelFormat
import android.view.Gravity
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.widget.FrameLayout
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.ComposeView
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.unit.dp
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.setViewTreeLifecycleOwner
import androidx.savedstate.SavedStateRegistryOwner
import androidx.savedstate.setViewTreeSavedStateRegistryOwner
import kotlinx.coroutines.flow.StateFlow
import kotlin.math.roundToInt

/**
 * Baloncuk ve sonuç paneli pencereleri (TYPE_APPLICATION_OVERLAY, `SYSTEM_ALERT_WINDOW`). Tapjacking'e karşı
 * `filterTouchesWhenObscured` açıktır (§3). Yakalama sırasında iki pencere de görünmez yapılır ki görüntüye
 * girmesin.
 */
internal class OverlayWindows<O>(
  private val context: Context,
  private val owner: O,
  private val controller: PanelController,
  private val systemDark: StateFlow<Boolean>,
  private val onBubbleTap: () -> Unit,
) where O : LifecycleOwner, O : SavedStateRegistryOwner {
  private val windowManager = context.getSystemService(WindowManager::class.java)
  private var bubble: ComposeView? = null
  private var bubbleParams: WindowManager.LayoutParams? = null
  private var panel: PanelFrame? = null
  private var panelParams: WindowManager.LayoutParams? = null

  /** Yakalama sürerken açılan pencere de görünmez başlar; aksi hâlde yeni panel kareye girer (ADR-064). */
  private var captureHidden = false

  fun showBubble() {
    if (bubble != null) return
    val density = context.resources.displayMetrics.density
    val sizePx = (BUBBLE_SIZE_DP * density).roundToInt()
    val screen = context.resources.displayMetrics
    val params = baseParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT).apply {
      flags = flags or WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
      gravity = Gravity.TOP or Gravity.START
      x = screen.widthPixels - sizePx - (8 * density).roundToInt()
      y = screen.heightPixels / 3
    }
    val view = composeView {
      Themed {
        Bubble(
          label = text(R.string.overlay_bubble_label),
          onTap = onBubbleTap,
          onDrag = { delta -> moveBubble(delta.x, delta.y) },
          onDragEnd = {},
        )
      }
    }
    windowManager.addView(view, params)
    bubble = view
    bubbleParams = params
  }

  fun showPanel() {
    if (panel != null) return
    val params = baseParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.WRAP_CONTENT).apply {
      flags = flags or WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH
      gravity = Gravity.BOTTOM
      alpha = if (captureHidden) 0f else 1f
    }
    val frame = PanelFrame(context, onDismiss = ::dismissFromOutside)
    frame.addView(
      composeView {
        Themed {
          val state by controller.state.collectAsState()
          val maxHeight = (LocalConfiguration.current.screenHeightDp * 0.7f).dp
          ResultPanel(state, controller, effects, maxHeight)
        }
      },
    )
    owner.attachTo(frame)
    windowManager.addView(frame, params)
    panel = frame
    panelParams = params
  }

  fun hidePanel() {
    panel?.let { windowManager.removeViewImmediate(it) }
    panel = null
    panelParams = null
  }

  /** Yakalama öncesi/sonrası: pencereleri görünmez yapar (pencere alfası, kompozitörde uygulanır). */
  fun setCaptureHidden(hidden: Boolean) {
    captureHidden = hidden
    val alpha = if (hidden) 0f else 1f
    bubble?.let { view -> bubbleParams?.let { it.alpha = alpha; windowManager.updateViewLayout(view, it) } }
    panel?.let { view -> panelParams?.let { it.alpha = alpha; windowManager.updateViewLayout(view, it) } }
  }

  fun removeAll() {
    hidePanel()
    bubble?.let { windowManager.removeViewImmediate(it) }
    bubble = null
    bubbleParams = null
  }

  private val effects = object : PanelEffects {
    override fun copy(text: String) {
      val clipboard = context.getSystemService(ClipboardManager::class.java)
      clipboard.setPrimaryClip(ClipData.newPlainText("çöpçatan.ai", text))
    }

    override fun setFocusable(focusable: Boolean) {
      val view = panel ?: return
      val params = panelParams ?: return
      params.flags = if (focusable) {
        params.flags and WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE.inv()
      } else {
        params.flags or WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
      }
      windowManager.updateViewLayout(view, params)
    }

    /** Uygulamanın mağaza ekranı (expo-router `/store`); yalnızca kendi paketimize yönlenir. */
    override fun openStore() {
      val store = Intent(Intent.ACTION_VIEW, Uri.parse(STORE_URI))
        .setPackage(context.packageName)
        .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
      try {
        context.startActivity(store)
      } catch (_: ActivityNotFoundException) {
        context.packageManager.getLaunchIntentForPackage(context.packageName)
          ?.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
          ?.let(context::startActivity)
      }
    }
  }

  private fun dismissFromOutside() {
    // Analiz sürerken dışarı dokunmak işi iptal etmez; sonuç gelince panel açık kalır.
    if (controller.state.value !is PanelState.Working) controller.close()
  }

  private fun moveBubble(dx: Float, dy: Float) {
    val view = bubble ?: return
    val params = bubbleParams ?: return
    val screen = context.resources.displayMetrics
    params.x = (params.x + dx.roundToInt()).coerceIn(0, screen.widthPixels - view.width)
    params.y = (params.y + dy.roundToInt()).coerceIn(0, screen.heightPixels - view.height)
    windowManager.updateViewLayout(view, params)
  }

  @Composable
  private fun Themed(content: @Composable () -> Unit) {
    val language by OverlaySettings.language.collectAsState()
    val theme by OverlaySettings.theme.collectAsState()
    val dark by systemDark.collectAsState()
    val resources = remember(language) { localizedResources(context, language) }
    val reduceMotion = remember { isReduceMotion(context) }
    OverlayTheme(dark = resolveDark(theme, dark), resources = resources, reduceMotion = reduceMotion, content = content)
  }

  private fun composeView(content: @Composable () -> Unit): ComposeView = ComposeView(context).apply {
    filterTouchesWhenObscured = true
    owner.attachTo(this)
    setContent(content)
  }

  private fun baseParams(width: Int, height: Int) = WindowManager.LayoutParams(
    width,
    height,
    WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
    WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
    PixelFormat.TRANSLUCENT,
  )

  private fun O.attachTo(view: View) {
    view.setViewTreeLifecycleOwner(this)
    view.setViewTreeSavedStateRegistryOwner(this)
  }

  private companion object {
    const val STORE_URI = "copcatan://store"
  }

  /** Dışarı dokunma ve geri tuşu paneli kapatır. */
  @SuppressLint("ViewConstructor")
  private class PanelFrame(context: Context, private val onDismiss: () -> Unit) : FrameLayout(context) {
    init {
      filterTouchesWhenObscured = true
    }

    override fun dispatchTouchEvent(event: MotionEvent): Boolean {
      if (event.actionMasked == MotionEvent.ACTION_OUTSIDE) {
        onDismiss()
        return true
      }
      return super.dispatchTouchEvent(event)
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
      if (event.keyCode == KeyEvent.KEYCODE_BACK && event.action == KeyEvent.ACTION_UP) {
        onDismiss()
        return true
      }
      return super.dispatchKeyEvent(event)
    }
  }
}
