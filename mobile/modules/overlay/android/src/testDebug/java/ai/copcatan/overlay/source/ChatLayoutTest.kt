package ai.copcatan.overlay.source

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Önizlemede konuşan çıkarımı (ADR-061). Konumlar 2026-12-13 telefon denemesindeki ekran görüntülerinden (720x1600)
 * oranlandı: sağ kullanıcı, sol karşı taraf; başlık ve yazı kutusu sayılmaz; çok satırlı balon tek mesaj.
 */
class ChatLayoutTest {
  private fun y(px: Int) = px / 1600f

  private fun left(text: String, top: Int, bottom: Int = top + 36, right: Float = 0.55f) =
    ReadLine(text, 0.07f, right, y(top), y(bottom))

  private fun right(text: String, top: Int, bottom: Int = top + 36, left: Float = 0.50f) =
    ReadLine(text, left, 0.93f, y(top), y(bottom))

  @Test
  fun `whatsapp yazi kutusu ve baslik sayilmaz, alinti ayri mesaj degil, son mesaj kullanicinin`() {
    val lines = listOf(
      ReadLine("Fikriye", 0.26f, 0.42f, y(95), y(135)),
      right("ögenin koyunu yeneğiz 16:16", 160, 185, left = 0.22f),
      right("gelivecen gari 16:16", 222),
      right("gidivecen gari 16:16", 306),
      left("Evet askim 16:16", 405, right = 0.45f),
      left("Jdjdnxnxn 16:16", 490, right = 0.43f),
      left("Köpeğimiz de olsun 16:16", 575, right = 0.62f),
      ReadLine("Fikriye", 0.32f, 0.47f, y(672), y(705)),
      ReadLine("Kendini de yappp", 0.32f, 0.66f, y(714), y(748)),
      right("hakkım bitti yaparım 16:22", 783, left = 0.31f),
      ReadLine("Fikriye", 0.40f, 0.55f, y(866), y(899)),
      ReadLine("Köpeğimiz de olsun", 0.40f, 0.79f, y(908), y(942)),
      right("enik alırız bi tane 16:22", 977, left = 0.39f),
      left("Tamamm 16:23", 1076, right = 0.40f),
      left("2 tane 16:23", 1160, right = 0.33f),
      left("Olur mu 16:23", 1245, right = 0.37f),
      right("olur aşkım 16:25", 1345, left = 0.53f),
      ReadLine("Mesaj", 0.14f, 0.29f, y(1440), y(1485)),
    )
    val read = ChatLayout.read(lines)
    assertEquals(
      listOf(
        "gelivecen gari", "gidivecen gari", "Evet askim", "Jdjdnxnxn", "Köpeğimiz de olsun", "hakkım bitti yaparım",
        "enik alırız bi tane", "Tamamm", "2 tane", "Olur mu", "olur aşkım",
      ),
      read.messages.map { it.text },
    )
    assertEquals(LineSpeaker.USER, read.messages.last().speaker)
    assertEquals(5, read.turns.size)
  }

  @Test
  fun `instagram cok satirli balon tek mesaj, yarim gorunen ust balon ve yazi kutusu sayilmaz`() {
    val lines = listOf(
      ReadLine("zeynep melis", 0.33f, 0.64f, y(165), y(200)),
      right("amam bekliyo", 120, 150, left = 0.55f),
      left("Arkadaşım bana aldı sanıcak", 255, right = 0.83f),
      left("Başta", 338, right = 0.31f),
      left("O yüzden adını da yazdım", 422, right = 0.76f),
      left("Bi tutsana dicem notu", 505, 541, right = 0.69f),
      left("görücek", 548, 584, right = 0.36f),
      right("Çok iyi düşünmüşsün", 648, left = 0.46f),
      left("Kolum ağrıdı", 748, right = 0.47f),
      left("Yemin ederim", 832, right = 0.50f),
      right("Nee ağır mı o kadar cidden", 933, left = 0.33f),
      left("Valla", 1035, right = 0.30f),
      left("Adama gösterişli bir şey", 1118, 1154, right = 0.73f),
      left("olsun dedim", 1162, 1198, right = 0.43f),
      left("En son yaparken", 1243, right = 0.56f),
      left("Yeşillikler falan da ekledi", 1325, 1361, right = 0.74f),
      left("bayağı", 1368, 1404, right = 0.31f),
      ReadLine("Mesaj...", 0.16f, 0.33f, y(1432), y(1475)),
    )
    val read = ChatLayout.read(lines)
    assertEquals(12, read.messages.size)
    assertEquals("Bi tutsana dicem notu görücek", read.messages[3].text)
    assertEquals("Yeşillikler falan da ekledi bayağı", read.messages.last().text)
    assertEquals(LineSpeaker.OTHER, read.messages.last().speaker)
    assertEquals(5, read.turns.size)
  }

  @Test
  fun `etiketli duzende ME kullanici diger etiket karsi taraf`() {
    val turns = ChatLayout.read(
      listOf(
        left("ME", 300, 330),
        left("hi bob", 340, 376),
        left("ROBERT", 420, 450),
        left("Hi sarah", 460, 496),
        left("ME", 560, 590),
        left("voice note soon", 600, 636),
      ),
    ).turns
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
