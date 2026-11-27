package ai.copcatan.overlay.capture

/**
 * Yakalanan ekranın JPEG baytları; yalnızca bellekte yaşar (§3): diske yazılmaz, loglanmaz, JS köprüsüne
 * girmez. [close] baytları sıfırlar; kullanan taraf `use {}` ile kapatır.
 */
class CapturedImage(bytes: ByteArray, val width: Int, val height: Int) : AutoCloseable {
  private var data: ByteArray? = bytes

  val isClosed: Boolean
    get() = data == null

  fun bytes(): ByteArray = checkNotNull(data) { "Görüntü silindi" }

  override fun close() {
    data?.fill(0)
    data = null
  }

  /** İçerik asla metne dökülmez. */
  override fun toString(): String = "CapturedImage(${width}x$height)"
}

sealed interface CaptureResult {
  class Ok(val image: CapturedImage) : CaptureResult

  data object Secure : CaptureResult

  data object Failed : CaptureResult
}
