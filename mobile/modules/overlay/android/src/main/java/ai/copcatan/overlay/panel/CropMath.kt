package ai.copcatan.overlay.panel

import ai.copcatan.overlay.model.CropRect
import kotlin.math.abs

/** Kırpma çerçevesinde sürüklenen parça. */
enum class CropHandle { TOP_LEFT, TOP_RIGHT, BOTTOM_LEFT, BOTTOM_RIGHT, MOVE, NONE }

/** Kırpma çerçevesinin saf hesabı (ADR-064); Android bağımlılığı yok, birim testli. Tüm değerler 0..1 oranıdır. */
object CropMath {
  /**
   * Dokunulan noktaya göre sürüklenecek parça: [radiusX]/[radiusY] içindeki en yakın köşe, yoksa çerçevenin içi
   * (taşıma), dışarısı hiçbiri.
   */
  fun pick(rect: CropRect, x: Float, y: Float, radiusX: Float, radiusY: Float): CropHandle {
    val corners = listOf(
      CropHandle.TOP_LEFT to (rect.left to rect.top),
      CropHandle.TOP_RIGHT to (rect.right to rect.top),
      CropHandle.BOTTOM_LEFT to (rect.left to rect.bottom),
      CropHandle.BOTTOM_RIGHT to (rect.right to rect.bottom),
    )
    val near = corners
      .filter { (_, p) -> abs(p.first - x) <= radiusX && abs(p.second - y) <= radiusY }
      .minByOrNull { (_, p) -> (p.first - x) * (p.first - x) + (p.second - y) * (p.second - y) }
    if (near != null) return near.first
    return if (x in rect.left..rect.right && y in rect.top..rect.bottom) CropHandle.MOVE else CropHandle.NONE
  }

  /**
   * Dokunuşu kırpma sahiplenir mi: köşe her zaman; taşıma yalnızca çerçeve tam resim değilken (tam resimde taşımanın
   * etkisi yok, dokunuş paneli kaydırabilsin).
   */
  fun capturesTouch(rect: CropRect, handle: CropHandle): Boolean =
    handle != CropHandle.NONE && !(handle == CropHandle.MOVE && rect.isFull)

  /** Sürükleme sonrası çerçeve: köşeler en küçük boyutun altına inmez, çerçeve görüntü dışına taşmaz. */
  fun drag(rect: CropRect, handle: CropHandle, dx: Float, dy: Float): CropRect {
    val min = CropRect.MIN_SIZE
    var l = rect.left
    var t = rect.top
    var r = rect.right
    var b = rect.bottom
    when (handle) {
      CropHandle.TOP_LEFT -> {
        l = (l + dx).coerceIn(0f, r - min)
        t = (t + dy).coerceIn(0f, b - min)
      }
      CropHandle.TOP_RIGHT -> {
        r = (r + dx).coerceIn(l + min, 1f)
        t = (t + dy).coerceIn(0f, b - min)
      }
      CropHandle.BOTTOM_LEFT -> {
        l = (l + dx).coerceIn(0f, r - min)
        b = (b + dy).coerceIn(t + min, 1f)
      }
      CropHandle.BOTTOM_RIGHT -> {
        r = (r + dx).coerceIn(l + min, 1f)
        b = (b + dy).coerceIn(t + min, 1f)
      }
      CropHandle.MOVE -> {
        val mx = dx.coerceIn(-l, 1f - r)
        val my = dy.coerceIn(-t, 1f - b)
        l += mx
        r += mx
        t += my
        b += my
      }
      CropHandle.NONE -> return rect
    }
    return CropRect(l.coerceIn(0f, 1f), t.coerceIn(0f, 1f), r.coerceIn(0f, 1f), b.coerceIn(0f, 1f))
  }
}
