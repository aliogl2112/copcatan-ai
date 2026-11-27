package ai.copcatan.overlay

import ai.copcatan.overlay.capture.CaptureMath
import ai.copcatan.overlay.capture.CapturedImage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CaptureMathTest {
  @Test
  fun `uzun kenar 1280'e indirilir, oran korunur`() {
    assertEquals(CaptureMath.Size(591, 1280), CaptureMath.scaledSize(1080, 2340))
    assertEquals(CaptureMath.Size(1280, 591), CaptureMath.scaledSize(2340, 1080))
  }

  @Test
  fun `kucuk goruntu buyutulmez`() {
    assertEquals(CaptureMath.Size(720, 1280), CaptureMath.scaledSize(720, 1280))
    assertEquals(CaptureMath.Size(400, 300), CaptureMath.scaledSize(400, 300))
  }

  @Test
  fun `durum ve gezinme cubugu kirpilir, gecersiz ic bosluk yok sayilir`() {
    assertEquals(CaptureMath.Crop(0, 80, 1080, 2340 - 80 - 120), CaptureMath.cropBars(1080, 2340, 80, 120))
    assertEquals(CaptureMath.Crop(0, 0, 1080, 2340), CaptureMath.cropBars(1080, 2340, 2000, 400))
    assertEquals(CaptureMath.Crop(0, 0, 100, 100), CaptureMath.cropBars(100, 100, -5, -5))
  }

  @Test
  fun `FLAG_SECURE siyah karesi algilanir`() {
    val black = IntArray(576) { 0xFF000000.toInt() }
    assertTrue(CaptureMath.isMostlyBlack(black))
    val nearlyBlack = IntArray(576) { 0xFF050505.toInt() }
    assertTrue(CaptureMath.isMostlyBlack(nearlyBlack))
  }

  @Test
  fun `koyu temali gercek ekran siyah sayilmaz`() {
    // Koyu tema zemini (#0F0A14) çoğunlukta, ama metin ve görseller var.
    val samples = IntArray(576) { i -> if (i % 10 == 0) 0xFFF6EFFA.toInt() else 0xFF0F0A14.toInt() }
    assertFalse(CaptureMath.isMostlyBlack(samples))
  }

  @Test
  fun `ornek izgarasi goruntu icinde kalir`() {
    val points = CaptureMath.sampleGrid(1080, 2000)
    assertTrue(points.size in 400..700)
    assertTrue(points.all { (x, y) -> x in 0 until 1080 && y in 0 until 2000 })
  }

  @Test
  fun `kapatilan goruntunun baytlari sifirlanir ve metne dokulmez`() {
    val bytes = byteArrayOf(1, 2, 3, 4)
    val image = CapturedImage(bytes, 2, 2)
    assertEquals("CapturedImage(2x2)", image.toString())
    image.close()
    assertTrue(image.isClosed)
    assertTrue(bytes.all { it == 0.toByte() })
  }
}
