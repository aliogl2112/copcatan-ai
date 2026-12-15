package ai.copcatan.overlay.panel

import ai.copcatan.overlay.model.CropRect
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CropMathTest {
  private val rect = CropRect(0.2f, 0.2f, 0.8f, 0.8f)

  @Test
  fun `kose, ic ve dis secimi`() {
    assertEquals(CropHandle.TOP_LEFT, CropMath.pick(rect, 0.21f, 0.19f, 0.05f, 0.05f))
    assertEquals(CropHandle.BOTTOM_RIGHT, CropMath.pick(rect, 0.8f, 0.82f, 0.05f, 0.05f))
    assertEquals(CropHandle.MOVE, CropMath.pick(rect, 0.5f, 0.5f, 0.05f, 0.05f))
    assertEquals(CropHandle.NONE, CropMath.pick(rect, 0.05f, 0.5f, 0.05f, 0.05f))
  }

  @Test
  fun `kose surukleme en kucuk boyutun altina inmez`() {
    val next = CropMath.drag(rect, CropHandle.TOP_LEFT, 0.9f, 0.9f)
    assertEquals(0.8f - CropRect.MIN_SIZE, next.left, 1e-5f)
    assertEquals(0.8f - CropRect.MIN_SIZE, next.top, 1e-5f)
    assertEquals(0.8f, next.right, 1e-5f)
  }

  @Test
  fun `tasima goruntu disina tasmaz ve boyut korunur`() {
    val next = CropMath.drag(rect, CropHandle.MOVE, 0.5f, -0.5f)
    assertEquals(1f, next.right, 1e-5f)
    assertEquals(0f, next.top, 1e-5f)
    assertEquals(0.6f, next.right - next.left, 1e-5f)
    assertEquals(0.6f, next.bottom - next.top, 1e-5f)
  }

  @Test
  fun `tam kare algisi`() {
    assertTrue(CropRect.FULL.isFull)
    assertFalse(rect.isFull)
    assertTrue(CropMath.drag(CropRect.FULL, CropHandle.NONE, 0.3f, 0.3f).isFull)
  }

  @Test
  fun `kose her zaman sahiplenilir, tam karede tasima kaydirmaya birakilir`() {
    assertTrue(CropMath.capturesTouch(CropRect.FULL, CropHandle.TOP_LEFT))
    assertFalse(CropMath.capturesTouch(CropRect.FULL, CropHandle.MOVE))
    assertTrue(CropMath.capturesTouch(rect, CropHandle.MOVE))
    assertFalse(CropMath.capturesTouch(rect, CropHandle.NONE))
  }

  @Test
  fun `resim kenarinin biraz disindaki dokunus da koseyi yakalar`() {
    assertEquals(CropHandle.BOTTOM_RIGHT, CropMath.pick(CropRect.FULL, 1.05f, 1.04f, 0.1f, 0.08f))
  }
}
