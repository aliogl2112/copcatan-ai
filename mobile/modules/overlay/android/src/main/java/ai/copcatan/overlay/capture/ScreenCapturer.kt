package ai.copcatan.overlay.capture

import android.content.Context
import android.graphics.Bitmap
import android.graphics.PixelFormat
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.Image
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.os.Build
import android.os.Handler
import android.util.DisplayMetrics
import android.view.WindowInsets
import android.view.WindowManager
import java.io.ByteArrayOutputStream
import kotlin.coroutines.resume
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull

/**
 * Tek kare yakalayıcı (§3). Oturum başında yüzeysiz bir VirtualDisplay açılır (Android 14+: projection başına tek
 * sanal ekran); kareler yalnızca [captureOnce] süresince bir ImageReader yüzeyine akar, sonra yüzey hemen
 * ayrılır. Görüntü diske yazılmaz, loglanmaz.
 */
internal class ScreenCapturer(
  private val context: Context,
  private val projection: MediaProjection,
  private val handler: Handler,
) {
  private var display: VirtualDisplay? = null

  private data class Metrics(val width: Int, val height: Int, val dpi: Int, val top: Int, val bottom: Int)

  fun start() {
    val m = metrics()
    display = projection.createVirtualDisplay(
      "copcatan-capture",
      m.width,
      m.height,
      m.dpi,
      DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
      null,
      null,
      handler,
    )
  }

  suspend fun captureOnce(): CaptureResult {
    val virtualDisplay = display ?: return CaptureResult.Failed
    val m = metrics()
    virtualDisplay.resize(m.width, m.height, m.dpi)
    val reader = ImageReader.newInstance(m.width, m.height, PixelFormat.RGBA_8888, 2)
    try {
      val image = withTimeoutOrNull(FRAME_TIMEOUT_MS) {
        suspendCancellableCoroutine<Image> { cont ->
          reader.setOnImageAvailableListener({ r ->
            val frame = r.acquireLatestImage() ?: return@setOnImageAvailableListener
            r.setOnImageAvailableListener(null, null)
            if (cont.isActive) cont.resume(frame) else frame.close()
          }, handler)
          virtualDisplay.surface = reader.surface
        }
      } ?: return CaptureResult.Failed
      virtualDisplay.surface = null
      return image.use { encode(it, m) }
    } finally {
      virtualDisplay.surface = null
      reader.close()
    }
  }

  fun release() {
    display?.release()
    display = null
  }

  private fun encode(image: Image, m: Metrics): CaptureResult {
    val plane = image.planes[0]
    val paddedWidth = plane.rowStride / plane.pixelStride
    val raw = Bitmap.createBitmap(paddedWidth, image.height, Bitmap.Config.ARGB_8888)
    raw.copyPixelsFromBuffer(plane.buffer)
    val crop = CaptureMath.cropBars(image.width, image.height, m.top, m.bottom)
    val cropped = Bitmap.createBitmap(raw, crop.x, crop.y, crop.width, crop.height)
    if (cropped !== raw) raw.recycle()

    val samples = CaptureMath.sampleGrid(cropped.width, cropped.height)
      .map { (x, y) -> cropped.getPixel(x, y) }
      .toIntArray()
    if (CaptureMath.isMostlyBlack(samples)) {
      cropped.recycle()
      return CaptureResult.Secure
    }

    val target = CaptureMath.scaledSize(cropped.width, cropped.height)
    val scaled = if (target.width == cropped.width) {
      cropped
    } else {
      Bitmap.createScaledBitmap(cropped, target.width, target.height, true)
    }
    if (scaled !== cropped) cropped.recycle()
    val stream = WipeableStream()
    try {
      // Bitmap.compress EXIF yazmaz (§3).
      scaled.compress(Bitmap.CompressFormat.JPEG, JPEG_QUALITY, stream)
      return CaptureResult.Ok(CapturedImage(stream.toByteArray(), scaled.width, scaled.height))
    } finally {
      stream.wipe()
      scaled.recycle()
    }
  }

  @Suppress("DEPRECATION")
  private fun metrics(): Metrics {
    val wm = context.getSystemService(WindowManager::class.java)
    val dpi = context.resources.displayMetrics.densityDpi
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
      val window = wm.maximumWindowMetrics
      val insets = window.windowInsets.getInsetsIgnoringVisibility(
        WindowInsets.Type.statusBars() or WindowInsets.Type.navigationBars() or WindowInsets.Type.displayCutout(),
      )
      return Metrics(window.bounds.width(), window.bounds.height(), dpi, insets.top, insets.bottom)
    }
    val dm = DisplayMetrics()
    wm.defaultDisplay.getRealMetrics(dm)
    val res = context.resources
    fun dimen(name: String): Int {
      val id = res.getIdentifier(name, "dimen", "android")
      return if (id > 0) res.getDimensionPixelSize(id) else 0
    }
    return Metrics(dm.widthPixels, dm.heightPixels, dpi, dimen("status_bar_height"), dimen("navigation_bar_height"))
  }

  /** İç tamponu sıfırlanabilen akış: JPEG baytlarının kopyası bellekte kalmaz. */
  private class WipeableStream : ByteArrayOutputStream(256 * 1024) {
    fun wipe() {
      buf.fill(0)
      reset()
    }
  }

  companion object {
    private const val FRAME_TIMEOUT_MS = 1_500L
    private const val JPEG_QUALITY = 80
  }
}
