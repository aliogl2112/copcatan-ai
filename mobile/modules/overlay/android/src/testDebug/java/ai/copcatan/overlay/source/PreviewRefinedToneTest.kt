package ai.copcatan.overlay.source

import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.Tone
import org.junit.Assert.assertEquals
import org.junit.Test

/** Önizleme kaynağı (yalnızca debug): ton düzeltmesi kart etiketini yeni tona taşır (cihaz denemesi 2026-11-28). */
class PreviewRefinedToneTest {
  @Test
  fun `daha X karti X tonuna gecirir`() {
    assertEquals(Tone.FLIRTY, previewRefinedTone(Tone.DISTANT, RefineAction.MORE_FLIRTY))
    assertEquals(Tone.BOLD, previewRefinedTone(Tone.DISTANT, RefineAction.MORE_BOLD))
    assertEquals(Tone.DISTANT, previewRefinedTone(Tone.FLIRTY, RefineAction.MORE_DISTANT))
    assertEquals(Tone.FRIENDLY, previewRefinedTone(Tone.BOLD, RefineAction.MORE_FRIENDLY))
  }

  @Test
  fun `tekrar uret tonu korur`() {
    Tone.entries.forEach { assertEquals(it, previewRefinedTone(it, RefineAction.REGENERATE)) }
  }
}
