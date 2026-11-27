package ai.copcatan.overlay.model

/** Kullanıcının seçtiği analiz modu (§2.3); son seçim hatırlanır. */
enum class AnalysisMode(val wire: String) {
  IMAGE("image"),
  CHAT("chat");

  companion object {
    fun fromWire(value: String?): AnalysisMode? = entries.firstOrNull { it.wire == value }
  }
}

/** Üç sabit ton (§1): her istekte her tondan tam bir öneri. */
enum class Tone(val wire: String) {
  DISTANT("distant"),
  BOLD("bold"),
  FLIRTY("flirty"),

  /** Yalnızca toparlama önerilerinde ve "Daha arkadaşça" düzeltmesinde (§4.8). */
  FRIENDLY("friendly");

  companion object {
    fun fromWire(value: String?): Tone? = entries.firstOrNull { it.wire == value }
  }
}

/** `POST /v1/suggestions/refine` eylemleri (§4.7). */
enum class RefineAction(val wire: String) {
  REGENERATE("regenerate"),
  MORE_FLIRTY("more_flirty"),
  MORE_DISTANT("more_distant"),
  MORE_FRIENDLY("more_friendly"),
  MORE_BOLD("more_bold"),
}

enum class AgeMode { AUTO, MANUAL }

data class AnalyzeRequest(
  val mode: AnalysisMode,
  /** null = otomatik tahmin. Elle girilen yaş 18 altıysa istek hiç oluşturulmaz (§4.6). */
  val otherPartyAge: Int?,
  val language: String,
  val detectLanguage: Boolean,
)

/** LLM çıktısı: arayüzde yalnızca düz metin olarak gösterilir (CLAUDE.md §3). */
data class Suggestion(val id: String, val tone: Tone, val text: String)

enum class FailureReason {
  /** FLAG_SECURE: yakalanan kare siyah (§3). */
  SECURE_CONTENT,

  /** Model `unsupported` döndü: ekranda fotoğraf/sohbet yok veya alakasız hassas içerik. */
  UNSUPPORTED,

  /** Reşit olmama şüphesi veya içerik tavanı (§4.6). */
  RESTRICTED,
  CAPTURE,
  UNAVAILABLE,
  GENERIC,
}

sealed interface AnalyzeOutcome {
  data class Success(
    val suggestions: List<Suggestion>,
    val contextToken: String?,
    /** Seçilen modla uyuşmuyorsa modelin algıladığı mod; arayüz geçişi önerir (§2.3). */
    val detectedMode: AnalysisMode?,
    /** Karşı taraf rahatsız: öneriler toparlama amaçlı, flörtöz/cüretkar düzeltme kapalı (§4.8). */
    val repair: Boolean = false,
  ) : AnalyzeOutcome

  /** Karşı taraf kesin dille konuşmak istemiyor: öneri yok, uyarı + isteğe bağlı saygılı kapanış (§4.8). */
  data class Boundary(val closing: String?) : AnalyzeOutcome

  data class Failure(val reason: FailureReason) : AnalyzeOutcome
}

sealed interface RefineOutcome {
  data class Success(
    val suggestion: Suggestion,
    val contextToken: String,
    val ceilingReached: Boolean,
  ) : RefineOutcome

  data class Failure(val reason: FailureReason) : RefineOutcome
}
