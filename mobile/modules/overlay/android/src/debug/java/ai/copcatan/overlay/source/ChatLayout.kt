package ai.copcatan.overlay.source

/** Ekrandan okunan bir satır: metin ve görüntü genişliğine oranlanmış yatay konum (0..1). */
data class ReadLine(val text: String, val left: Float, val right: Float, val top: Float)

enum class LineSpeaker { USER, OTHER }

data class ChatTurnRead(val speaker: LineSpeaker, val text: String)

/**
 * YALNIZCA debug önizleme (ADR-061): cihazda okunan satırlardan kimin ne yazdığını çıkarır. Gerçek üretimde bu kararı
 * model verir (system.v3 "Who is speaking"); burada aynı kurallar basit hâliyle uygulanır ki önizleme gerçekçi olsun.
 *
 * - Baloncuk uygulamaları (WhatsApp, Instagram, Tinder, Bumble, Facebook...): sağa yaslı satır kullanıcının, sola yaslı
 *   satır karşı tarafın. Ortalanmış satırlar (tarih, "4 okunmamış mesaj") sayılmaz.
 * - Etiket uygulamaları (Snapchat): mesajlar alt alta, üstünde gönderen etiketi. "BEN", "ME", "Ben" kullanıcı; başka
 *   tek kelimelik büyük harfli etiket karşı taraf.
 */
object ChatLayout {
  private val selfLabels = setOf("ben", "me", "you", "sen")
  private val time = Regex("""^\d{1,2}[:.]\d{2}(\s?(am|pm|öö|ös))?$""", RegexOption.IGNORE_CASE)
  private val status = Regex(
    """^(görüldü|seen|delivered|iletildi|okundu|read|typing|yazıyor|today|bugün|dün|yesterday|online|çevrimiçi)\b.*""",
    RegexOption.IGNORE_CASE,
  )

  /** Saat, durum ve çok kısa gürültü satırlarını atar. */
  fun isNoise(text: String): Boolean {
    val t = text.trim()
    return t.length < 2 || time.matches(t) || status.matches(t) || t.all { !it.isLetter() }
  }

  /** Okunan satırlardan sıraları çıkarır (eskiden yeniye). Sohbet düzeni bulunamazsa boş liste. */
  fun turns(lines: List<ReadLine>): List<ChatTurnRead> {
    val ordered = lines.filterNot { isNoise(it.text) }.sortedBy { it.top }
    val assigned = if (ordered.any { it.text.trim().lowercase() in selfLabels }) labelled(ordered) else aligned(ordered)
    val turns = mutableListOf<ChatTurnRead>()
    for ((speaker, text) in assigned) {
      val last = turns.lastOrNull()
      if (last != null && last.speaker == speaker) {
        turns[turns.lastIndex] = last.copy(text = last.text + " " + text)
      } else {
        turns += ChatTurnRead(speaker, text)
      }
    }
    return turns
  }

  /** Sohbet sıkıcı mı: son birkaç sıra kısa ve soru yok (system.v3 "Keeping the chat alive"). */
  fun isDull(turns: List<ChatTurnRead>): Boolean {
    val recent = turns.takeLast(4)
    return recent.size >= 3 && recent.all { it.text.length <= 28 } && recent.takeLast(2).none { '?' in it.text }
  }

  private fun aligned(lines: List<ReadLine>): List<Pair<LineSpeaker, String>> = lines.mapNotNull { line ->
    val center = (line.left + line.right) / 2
    when {
      line.left > 0.30f && center > 0.55f -> LineSpeaker.USER to line.text.trim()
      line.right < 0.75f && center < 0.45f -> LineSpeaker.OTHER to line.text.trim()
      else -> null
    }
  }

  private fun labelled(lines: List<ReadLine>): List<Pair<LineSpeaker, String>> {
    val result = mutableListOf<Pair<LineSpeaker, String>>()
    var current: LineSpeaker? = null
    for (line in lines) {
      val text = line.text.trim()
      val lower = text.lowercase()
      when {
        lower in selfLabels -> current = LineSpeaker.USER
        isOtherLabel(text) -> current = LineSpeaker.OTHER
        current != null -> result += current to text
      }
    }
    return result
  }

  /** Karşı tarafın etiketi: tek kelime, tamamı büyük harf (ör. ROBERT). */
  private fun isOtherLabel(text: String): Boolean =
    text.length in 2..20 && ' ' !in text && text.any { it.isLetter() } && text.filter { it.isLetter() }.all { it.isUpperCase() }
}
