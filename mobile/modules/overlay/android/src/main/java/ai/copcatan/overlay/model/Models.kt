package ai.copcatan.overlay.model

/** Kullanıcının seçtiği analiz modu (§2.3); son seçim hatırlanır. */
enum class AnalysisMode(val wire: String) {
  IMAGE("image"),
  CHAT("chat"),

  /** Profil analizi (§4.10): "Ekran ekle" ile ekranlar toplanır, Üret notlardan ilk DM yazar. */
  PROFILE("profile");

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

/** "Bildir" nedeni (§4.5, §11, ADR-049); `POST /v1/suggestions/reports`. */
enum class ReportReason(val wire: String) {
  SEXUAL("sexual"),
  HARASSMENT("harassment"),
  HATE("hate"),
  MINOR("minor"),
  SELF_HARM("self_harm"),
  OTHER("other"),
}

/** Sohbet modunda neye cevap verileceği (§4.3, ADR-040). */
enum class ChatTarget(val wire: String) {
  /** Karşı tarafın son kesintisiz mesaj grubu. */
  GENERAL("general"),

  /** Kullanıcının donmuş karede dokunduğu mesaj; yalnızca dokunma konumu gönderilir. */
  SELECTED("selected"),
}

/** Sohbetin yönü (§4.9); izin kararı sunucuda. */
enum class ChatGoal(val wire: String) {
  REPLY("reply"),
  STEER_FLIRTY("steer_flirty"),
  STEER_BOLD("steer_bold"),
  REVIVE("revive"),
}

enum class Speaker(val wire: String) {
  USER("user"),
  OTHER("other"),
  UNKNOWN("unknown");

  companion object {
    fun fromWire(value: String?): Speaker = entries.firstOrNull { it.wire == value } ?: UNKNOWN
  }
}

/** Donmuş karede dokunulan nokta: sol üstten 0..1 oranı. Kare değil, yalnızca bu iki sayı gönderilir. */
data class NormalizedPoint(val x: Float, val y: Float) {
  init {
    require(x in 0f..1f && y in 0f..1f) { "Nokta 0..1 aralığında olmalı" }
  }
}

data class AnalyzeRequest(
  val mode: AnalysisMode,
  /** null = otomatik tahmin. Elle girilen yaş 18 altıysa istek hiç oluşturulmaz (§4.6). */
  val otherPartyAge: Int?,
  val language: String,
  val detectLanguage: Boolean,
  val target: ChatTarget = ChatTarget.GENERAL,
  val selectedPoint: NormalizedPoint? = null,
  val goal: ChatGoal = ChatGoal.REPLY,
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

  /** 402 insufficient_credits: panel mağazaya yönlendirir (§7). */
  INSUFFICIENT_CREDITS,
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
    /** Konuşan ipuçları belirsiz: panel "Son mesaj karşı taraftan mı?" diye sorar (§4.3). */
    val speakerUncertain: Boolean = false,
    /** Modelin son sıra için belirlediği konuşan. */
    val lastSpeaker: Speaker = Speaker.UNKNOWN,
    /** İstenen yönlendirme karşı tarafın sinyali nedeniyle uygulanmadı (§4.9). */
    val goalBlocked: Boolean = false,
    /** Profilde az kişisel içerik: öneriler daha genel (§4.10). */
    val lowPersonalContent: Boolean = false,
  ) : AnalyzeOutcome

  /** Karşı taraf kesin dille konuşmak istemiyor: öneri yok, uyarı + isteğe bağlı saygılı kapanış (§4.8). */
  data class Boundary(val closing: String?) : AnalyzeOutcome

  data class Failure(val reason: FailureReason) : AnalyzeOutcome
}

/** Profil "Ekran ekle" sonucu (ADR-039). Notlar istemciye gelmez; yalnızca sayaç, Üret'in hak maliyeti ve şifreli token. */
sealed interface ProfileScreenOutcome {
  /** [counted] false: ekranda profil bulunamadı, sayılmadı. */
  data class Progress(
    val profileToken: String?,
    val screens: Int,
    val cost: Int?,
    val maxScreens: Int,
    val counted: Boolean,
    val full: Boolean = false,
  ) : ProfileScreenOutcome

  /** Reşit olmama işareti: oturum kilitlendi, öneri üretilmez (§4.6). */
  data object Locked : ProfileScreenOutcome

  data class Failure(val reason: FailureReason) : ProfileScreenOutcome
}

sealed interface RefineOutcome {
  data class Success(
    val suggestion: Suggestion,
    val contextToken: String,
    val ceilingReached: Boolean,
  ) : RefineOutcome

  data class Failure(val reason: FailureReason) : RefineOutcome
}
