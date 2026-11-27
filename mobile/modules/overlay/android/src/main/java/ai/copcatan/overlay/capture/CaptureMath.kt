package ai.copcatan.overlay.capture

/** Yakalama hattının saf hesapları (birim testli). */
object CaptureMath {
  /** §3: uzun kenar en fazla 1280 px. */
  const val MAX_LONG_EDGE = 1280

  data class Size(val width: Int, val height: Int)

  data class Crop(val x: Int, val y: Int, val width: Int, val height: Int)

  /** En-boy oranını koruyarak uzun kenarı [maxEdge]'e indirir; küçük görüntü büyütülmez. */
  fun scaledSize(width: Int, height: Int, maxEdge: Int = MAX_LONG_EDGE): Size {
    require(width > 0 && height > 0) { "Boyut pozitif olmalı" }
    val longEdge = maxOf(width, height)
    if (longEdge <= maxEdge) return Size(width, height)
    val scale = maxEdge.toDouble() / longEdge
    return Size(
      maxOf(1, Math.round(width * scale).toInt()),
      maxOf(1, Math.round(height * scale).toInt()),
    )
  }

  /** Durum çubuğu (üst) ve gezinme çubuğu (alt) kırpılır (§3). Geçersiz iç boşlukta görüntünün tamamı döner. */
  fun cropBars(width: Int, height: Int, topInset: Int, bottomInset: Int): Crop {
    val top = topInset.coerceAtLeast(0)
    val bottom = bottomInset.coerceAtLeast(0)
    if (top + bottom >= height) return Crop(0, 0, width, height)
    return Crop(0, top, width, height - top - bottom)
  }

  /**
   * FLAG_SECURE pencereleri MediaProjection'da siyah gelir (§3). Örneklenen ARGB piksellerin [ratio] kadarı
   * [threshold] parlaklığın altındaysa kare "güvenli içerik" sayılır.
   */
  fun isMostlyBlack(samples: IntArray, threshold: Int = 12, ratio: Double = 0.98): Boolean {
    if (samples.isEmpty()) return true
    val dark = samples.count { argb ->
      val r = (argb shr 16) and 0xFF
      val g = (argb shr 8) and 0xFF
      val b = argb and 0xFF
      // ITU-R BT.601 yaklaşık parlaklık
      (r * 299 + g * 587 + b * 114) / 1000 < threshold
    }
    return dark >= samples.size * ratio
  }

  /** Görüntü üzerinde eşit aralıklı örnek noktaları (sütun, satır). */
  fun sampleGrid(width: Int, height: Int, perAxis: Int = 24): List<Pair<Int, Int>> {
    val stepX = maxOf(1, width / perAxis)
    val stepY = maxOf(1, height / perAxis)
    return (stepX / 2 until width step stepX).flatMap { x ->
      (stepY / 2 until height step stepY).map { y -> x to y }
    }
  }
}
