package ai.copcatan.overlay.source

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Önizlemede konuşan çıkarımı (ADR-061): sağ kullanıcı, sol karşı taraf; etiketli düzende BEN/ME kullanıcı. */
class ChatLayoutTest {
  private fun left(text: String, top: Float) = ReadLine(text, 0.05f, 0.45f, top)

  private fun right(text: String, top: Float) = ReadLine(text, 0.55f, 0.95f, top)

  @Test
  fun `baloncuk duzeninde sag kullanici sol karsi taraf ve ardisik mesajlar tek sira`() {
    val turns = ChatLayout.turns(
      listOf(
        right("claudeyi açtım", 0.10f),
        ReadLine("4 okunmamış mesaj", 0.35f, 0.65f, 0.20f),
        left("Spor yaptım çamaşır yıkadım", 0.30f),
        left("Kahve içiyorum", 0.40f),
        ReadLine("14:07", 0.40f, 0.48f, 0.42f),
      ),
    )
    assertEquals(listOf(LineSpeaker.USER, LineSpeaker.OTHER), turns.map { it.speaker })
    assertEquals("Spor yaptım çamaşır yıkadım Kahve içiyorum", turns.last().text)
  }

  @Test
  fun `etiketli duzende ME kullanici diger etiket karsi taraf`() {
    val turns = ChatLayout.turns(
      listOf(
        left("ME", 0.10f),
        left("hi bob", 0.15f),
        left("ROBERT", 0.20f),
        left("Hi sarah", 0.25f),
        left("ME", 0.30f),
        left("voice note soon", 0.35f),
      ),
    )
    assertEquals(listOf(LineSpeaker.USER, LineSpeaker.OTHER, LineSpeaker.USER), turns.map { it.speaker })
  }

  @Test
  fun `kisa ve sorusuz son siralar sohbeti sikici yapar`() {
    val dull = listOf(
      ChatTurnRead(LineSpeaker.USER, "selam"),
      ChatTurnRead(LineSpeaker.OTHER, "selamm"),
      ChatTurnRead(LineSpeaker.USER, "naber napıyosun"),
      ChatTurnRead(LineSpeaker.OTHER, "iyii yatıyorum öyle"),
    )
    assertTrue(ChatLayout.isDull(dull))
    assertFalse(ChatLayout.isDull(dull + ChatTurnRead(LineSpeaker.OTHER, "sen hafta sonu ne yapıyorsun?")))
  }
}
