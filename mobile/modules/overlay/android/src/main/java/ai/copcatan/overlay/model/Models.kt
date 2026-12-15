package ai.copcatan.overlay.model

/** Kullanıcının seçtiği analiz modu (§2.3); son seçim hatırlanır. */
enum class AnalysisMode(val wire: String) {
  IMAGE("image"),
  CHAT("chat"),

  /** Profil analizi (§4.10): "Ekran ekle" ile ekranlar toplanır, Üret notlardan ilk DM yazar. */
  PROFILE("profile");

  companion object {
    fun fromWire(value: String?): AnalysisMode? = entries.firstOrNull { it.wire == value }

    /**
     * Panelde seçilebilen modlar. Profil analizi bu aşamada uygulamada yok (kullanıcı kararı, 2026-12-13, ADR-061);
     * kodu duruyor, açmak için PROFILE satırını geri al.
     */
    val available: List<AnalysisMode> = listOf(
      IMAGE,
      CHAT,
      // PROFILE,
    )
  }
}

/** Üç kart tonu (ADR-061): Arkadaşça, Flörtöz, Cüretkar. Kartın tonu ton düzeltmede değişmez. */
enum class Tone(val wire: String) {
  FRIENDLY("friendly"),
  FLIRTY("flirty"),
  BOLD("bold"),

  /** Yalnızca karşı taraf rahatsızken toparlama önerisi (§4.8). */
  DISTANT("distant");

  /** Kartta gösterilen ton düğmeleri: yalnızca kendi tonunu güçlendiren düğme ve "Daha mesafeli" (sunucu da denetler). */
  val actions: List<RefineAction>
    get() = when (this) {
      FRIENDLY -> listOf(RefineAction.MORE_FRIENDLY, RefineAction.MORE_DISTANT)
      FLIRTY -> listOf(RefineAction.MORE_DISTANT, RefineAction.MORE_FLIRTY)
      BOLD -> listOf(RefineAction.MORE_DISTANT, RefineAction.MORE_BOLD)
      DISTANT -> listOf(RefineAction.MORE_DISTANT)
    }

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

/** Kullanıcının ve karşı tarafın cinsiyeti (ADR-062): panelde elle seçilir, yalnızca üslup için sunucuya gider. */
enum class Gender(val wire: String) {
  FEMALE("female"),
  MALE("male");

  companion object {
    fun fromWire(value: String?): Gender? = entries.firstOrNull { it.wire == value }
  }
}

/** Üretimden önce cihazda yapılan ekran kontrolünün sonucu (ADR-062): boş ekranda istek gitmez, hak ve token harcanmaz. */
enum class ScreenCheck { OK, NO_CHAT, NO_IMAGE }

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

/** Donmuş karede dokunulan nokta: sol üstten 0..1 oranı. Kare değil, yalnızca bu iki sayı gönderilir. */
data class NormalizedPoint(val x: Float, val y: Float) {
  init {
    require(x in 0f..1f && y in 0f..1f) { "Nokta 0..1 aralığında olmalı" }
  }
}

/**
 * Görsel modunda kullanıcının kırptığı alan, karenin 0..1 oranı (ADR-064). Yalnızca bu alan gönderilir; gereksiz
 * ayrıntı modeli karıştırmasın.
 */
data class CropRect(val left: Float, val top: Float, val right: Float, val bottom: Float) {
  init {
    require(left in 0f..1f && top in 0f..1f && right in 0f..1f && bottom in 0f..1f) { "Kırpma 0..1 aralığında olmalı" }
    require(right - left >= MIN_SIZE - EPSILON && bottom - top >= MIN_SIZE - EPSILON) { "Kırpma alanı çok küçük" }
  }

  val isFull: Boolean
    get() = left <= EPSILON && top <= EPSILON && right >= 1f - EPSILON && bottom >= 1f - EPSILON

  companion object {
    /** Kenar başına en küçük oran; daha küçüğü okunamaz. */
    const val MIN_SIZE = 0.15f
    private const val EPSILON = 0.001f
    val FULL = CropRect(0f, 0f, 1f, 1f)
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
  val userGender: Gender? = null,
  val otherGender: Gender? = null,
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

  /** Cihazda kontrol: ekranda cevaplanacak mesaj yok; istek gitmedi (ADR-062). */
  NO_CHAT,

  /** Cihazda kontrol: ekranda görsel yok; istek gitmedi (ADR-062). */
  NO_IMAGE,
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
    /** Profilde az kişisel içerik: öneriler daha genel (§4.10). */
    val lowPersonalContent: Boolean = false,
    /** Yalnızca debug önizleme: cihazda ekrandan okunanların kısa özeti (ADR-061); gerçek kaynakta null. */
    val previewReadout: String? = null,
    /** Modelin tahmin ettiği yetişkin yaş aralığı ("25-34"); yaş elle girildiyse veya bilinmiyorsa null (ADR-066). */
    val estimatedAgeBand: String? = null,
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
    /** Yalnızca debug önizleme: eklenen ekrandan cihazda okunanlar (ADR-061). */
    val readout: String? = null,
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
