package ai.copcatan.overlay.capture

import ai.copcatan.overlay.model.CropRect
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import java.io.ByteArrayOutputStream
import kotlin.math.roundToInt

/**
 * Görsel modunda kullanıcının seçtiği alanı keser (ADR-064). Yalnızca bellekte çalışır: ara bitmap'ler geri
 * dönüştürülür, JPEG tamponu sıfırlanır, diske hiçbir şey yazılmaz (§3). Kaynak görüntü kapatılmaz.
 */
internal object ImageCropper {
  fun crop(image: CapturedImage, rect: CropRect): CapturedImage {
    val bytes = image.bytes()
    if (rect.isFull) return CapturedImage(bytes.copyOf(), image.width, image.height)
    val source = checkNotNull(BitmapFactory.decodeByteArray(bytes, 0, bytes.size)) { "Görüntü çözülemedi" }
    try {
      val left = (rect.left * source.width).roundToInt().coerceIn(0, source.width - 1)
      val top = (rect.top * source.height).roundToInt().coerceIn(0, source.height - 1)
      val width = ((rect.right - rect.left) * source.width).roundToInt().coerceIn(1, source.width - left)
      val height = ((rect.bottom - rect.top) * source.height).roundToInt().coerceIn(1, source.height - top)
      val cut = Bitmap.createBitmap(source, left, top, width, height)
      val stream = WipeableStream()
      try {
        // Bitmap.compress EXIF yazmaz (§3).
        cut.compress(Bitmap.CompressFormat.JPEG, JPEG_QUALITY, stream)
        return CapturedImage(stream.toByteArray(), cut.width, cut.height)
      } finally {
        stream.wipe()
        if (cut !== source) cut.recycle()
      }
    } finally {
      source.recycle()
    }
  }

  const val JPEG_QUALITY = 80
}

/** İç tamponu sıfırlanabilen akış: JPEG baytlarının kopyası bellekte kalmaz. */
internal class WipeableStream : ByteArrayOutputStream(256 * 1024) {
  fun wipe() {
    buf.fill(0)
    reset()
  }
}
