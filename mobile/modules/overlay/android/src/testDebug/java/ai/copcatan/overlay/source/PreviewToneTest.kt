package ai.copcatan.overlay.source

import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.Tone
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Önizleme ton düzeltmesi sunucuyla aynı kuralda (ADR-061): kart tonu değişmez, yoğunluk 0..3 arasında kayar. */
class PreviewToneTest {
  @Test
  fun `kart dugmeleri istenen setle ayni`() {
    assertEquals(listOf(RefineAction.MORE_FRIENDLY, RefineAction.MORE_DISTANT), Tone.FRIENDLY.actions)
    assertEquals(listOf(RefineAction.MORE_DISTANT, RefineAction.MORE_FLIRTY), Tone.FLIRTY.actions)
    assertEquals(listOf(RefineAction.MORE_DISTANT, RefineAction.MORE_BOLD), Tone.BOLD.actions)
  }

  @Test
  fun `guclendirme tavanda durur ve sinira ulasildigini soyler`() {
    var level = 1
    level = previewIntensity(Tone.FLIRTY, level, RefineAction.MORE_FLIRTY).first
    level = previewIntensity(Tone.FLIRTY, level, RefineAction.MORE_FLIRTY).first
    assertEquals(3, level)
    val (next, limit) = previewIntensity(Tone.FLIRTY, level, RefineAction.MORE_FLIRTY)
    assertEquals(3, next)
    assertTrue(limit)
  }

  @Test
  fun `daha mesafeli tonu korur yalnizca yumusatir`() {
    val (next, limit) = previewIntensity(Tone.BOLD, 1, RefineAction.MORE_DISTANT)
    assertEquals(0, next)
    assertFalse(limit)
    assertTrue(previewIntensity(Tone.BOLD, 0, RefineAction.MORE_DISTANT).second)
  }

  @Test
  fun `tekrar uret yogunlugu degistirmez`() {
    assertEquals(2 to false, previewIntensity(Tone.FRIENDLY, 2, RefineAction.REGENERATE))
  }
}
