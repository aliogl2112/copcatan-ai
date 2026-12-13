package ai.copcatan.overlay.source

/** Ekrandan okunan bir satır: metin ve görüntü boyutuna oranlanmış konum (0..1). */
data class ReadLine(val text: String, val left: Float, val right: Float, val top: Float, val bottom: Float = top + 0.02f)

enum class LineSpeaker { USER, OTHER }

/** Tek bir mesaj balonu. */
data class ChatMessageRead(val speaker: LineSpeaker, val text: String)

/** Aynı kişinin art arda gönderdiği mesajlar tek "konuşma sırası"dır. */
data class ChatTurnRead(val speaker: LineSpeaker, val text: String, val messages: Int = 1)

/** Okuma sonucu: tek tek mesajlar ve onlardan oluşan konuşma sıraları. */
data class ChatRead(val messages: List<ChatMessageRead>, val turns: List<ChatTurnRead>)

/**
 * YALNIZCA debug önizleme (ADR-061): cihazda okunan satırlardan kimin ne yazdığını çıkarır. Gerçek üretimde bu kararı
 * model verir (system.v3 "Who is speaking"); burada aynı kurallar basit hâliyle uygulanır ki önizleme gerçekçi olsun.
 *
 * - Üst başlık (kişi adı, kullanıcı adı, yarım görünen balon) ve alttaki yazı kutusu ("Mesaj", "Message") sayılmaz.
 * - Baloncuk uygulamaları: sağa yaslı satır kullanıcının, sola yaslı satır karşı tarafın. Ortalanmış satırlar (tarih,
 *   "4 okunmamış mesaj") sayılmaz. Satır sonundaki saat ve okundu işaretleri metinden atılır.
 * - Aynı balondaki satırlar (aralarında satır yüksekliğinden küçük boşluk) tek mesajdır.
 * - Yanıt alıntısı: başlıktaki isimle başlayan kutu (isim + alıntılanan satır) ayrı mesaj sayılmaz.
 * - Etiket uygulamaları (Snapchat): üstte gönderen etiketi; "BEN", "ME" kullanıcı, başka büyük harfli etiket karşı taraf.
 */
object ChatLayout {
  /** Bu oranın üstündeki satırlar uygulama başlığıdır. */
  const val HEADER_LIMIT = 0.12f

  /** Bu oranın altında başlayan satırlar yazı kutusu ve klavye bölgesidir. */
  const val INPUT_LIMIT = 0.885f

  private val selfLabels = setOf("ben", "me", "you", "sen")
  private val time = Regex("""^\d{1,2}[:.]\d{2}(\s?(am|pm|öö|ös))?$""", RegexOption.IGNORE_CASE)
  private val trailingTime = Regex("""\s+\d{1,2}[:.]\d{2}(\s?(am|pm))?[\s✓✔√/]*$""", RegexOption.IGNORE_CASE)
  private val status = Regex(
    """^(görüldü|seen|delivered|iletildi|okundu|read|typing|yazıyor|today|bugün|dün|yesterday|online|çevrimiçi|\d+ okunmamış mesaj|\d+ unread messages?)\b.*""",
    RegexOption.IGNORE_CASE,
  )
  private val placeholder = Regex(
    """^(mesaj|mesaj yaz|message|send a message|type a message|write a message|chat|sohbet)\W*$""",
    RegexOption.IGNORE_CASE,
  )

  /** Saat, durum, yazı kutusu ve çok kısa gürültü satırlarını tanır. */
  fun isNoise(text: String): Boolean {
    val t = clean(text)
    return t.length < 2 || time.matches(t) || status.matches(t) || placeholder.matches(t) || t.all { !it.isLetter() }
  }

  /** Satır sonundaki saat ve okundu işaretini atar ("Evet askim 16:16" → "Evet askim"). */
  fun clean(text: String): String = text.trim().replace(trailingTime, "").trim()

  /** Okunan satırlardan mesajları ve konuşma sıralarını çıkarır (eskiden yeniye). Sohbet bulunamazsa boş. */
  fun read(lines: List<ReadLine>): ChatRead {
    val header = lines.filter { it.top < HEADER_LIMIT }.map { key(it.text) }.filter { it.length >= 2 }.toSet()
    val body = lines
      .filter { it.top >= HEADER_LIMIT && it.top < INPUT_LIMIT && !isNoise(it.text) }
      .sortedBy { it.top }
    val placed = if (body.any { clean(it.text).lowercase() in selfLabels }) labelled(body) else aligned(body, header)
    val messages = bubbles(placed)
    val turns = mutableListOf<ChatTurnRead>()
    for (m in messages) {
      val last = turns.lastOrNull()
      turns += if (last != null && last.speaker == m.speaker) {
        turns.removeAt(turns.lastIndex)
        last.copy(text = last.text + " " + m.text, messages = last.messages + 1)
      } else {
        ChatTurnRead(m.speaker, m.text)
      }
    }
    return ChatRead(messages, turns)
  }

  /** Geriye uyumluluk: yalnızca konuşma sıraları. */
  fun turns(lines: List<ReadLine>): List<ChatTurnRead> = read(lines).turns

  /** Sohbet sıkıcı mı: son birkaç sıra kısa ve soru yok (system.v3 "Keeping the chat alive"). */
  fun isDull(turns: List<ChatTurnRead>): Boolean {
    val recent = turns.takeLast(4)
    return recent.size >= 3 && recent.all { it.text.length <= 28 } && recent.takeLast(2).none { '?' in it.text }
  }

  private data class Placed(val speaker: LineSpeaker, val line: ReadLine)

  private fun aligned(lines: List<ReadLine>, header: Set<String>): List<Placed> {
    val result = mutableListOf<Placed>()
    var skipQuoteBody = false
    for (line in lines) {
      if (skipQuoteBody) {
        // Alıntı kutusunun ikinci satırı (alıntılanan eski mesaj): ayrı mesaj değildir.
        skipQuoteBody = false
        continue
      }
      if (key(line.text) in header) {
        skipQuoteBody = true
        continue
      }
      // Uzun mesajlar ekranın diğer yarısına taşar: konuşanı balonun başladığı kenar belirler.
      val center = (line.left + line.right) / 2
      when {
        line.left < 0.25f -> result += Placed(LineSpeaker.OTHER, line)
        center > 0.55f -> result += Placed(LineSpeaker.USER, line)
      }
    }
    return result
  }

  private fun labelled(lines: List<ReadLine>): List<Placed> {
    val result = mutableListOf<Placed>()
    var current: LineSpeaker? = null
    for (line in lines) {
      val text = clean(line.text)
      when {
        text.lowercase() in selfLabels -> current = LineSpeaker.USER
        isOtherLabel(text) -> current = LineSpeaker.OTHER
        current != null -> result += Placed(current, line)
      }
    }
    return result
  }

  /** Aynı kişinin, aralarında satır yüksekliğinden küçük boşluk olan satırları tek balondur. */
  private fun bubbles(placed: List<Placed>): List<ChatMessageRead> {
    val result = mutableListOf<ChatMessageRead>()
    var prev: Placed? = null
    for (p in placed) {
      val text = clean(p.line.text)
      val before = prev
      val sameBubble = before != null && before.speaker == p.speaker &&
        p.line.top - before.line.bottom < (before.line.bottom - before.line.top) * 0.6f
      if (sameBubble && result.isNotEmpty()) {
        val last = result.removeAt(result.lastIndex)
        result += last.copy(text = last.text + " " + text)
      } else {
        result += ChatMessageRead(p.speaker, text)
      }
      prev = p
    }
    return result
  }

  private fun key(text: String): String = text.filter { it.isLetterOrDigit() }.lowercase()

  /** Karşı tarafın etiketi: tek kelime, tamamı büyük harf (ör. ROBERT). */
  private fun isOtherLabel(text: String): Boolean =
    text.length in 2..20 && ' ' !in text && text.any { it.isLetter() } && text.filter { it.isLetter() }.all { it.isUpperCase() }
}
