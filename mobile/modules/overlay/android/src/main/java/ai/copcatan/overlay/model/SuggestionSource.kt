package ai.copcatan.overlay.model

import ai.copcatan.overlay.capture.CapturedImage

/**
 * Öneri kaynağı. Gerçek uygulama `/v1/suggestions/analyze|refine` çağrısını native tarafta yapar (görüntü JS
 * köprüsüne girmez, ADR-027); anahtarlar gelene kadar debug derlemede yerel önizleme kaynağı kullanılır (ADR-030).
 */
interface SuggestionSource {
  /** true: yerel örnek veri, ekran gerçekte analiz edilmez (yalnızca debug). Panel kullanıcıyı uyarır. */
  val isPreview: Boolean
    get() = false

  /** [image] çağıran tarafından kapatılır (baytlar sıfırlanır); kaynak kopyasını tutmaz. */
  suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome

  suspend fun refine(
    contextToken: String,
    suggestion: Suggestion,
    currentText: String,
    action: RefineAction,
  ): RefineOutcome

  /**
   * Konuşan düzeltmesi (§4.3): ekran yeniden gönderilmez; sunucu bağlamdaki son sıranın konuşanını değiştirip
   * 3 öneriyi yeniden üretir (ton düzeltme gibi ücretlendirilir).
   */
  suspend fun correctSpeaker(contextToken: String, lastSpeaker: Speaker): AnalyzeOutcome

  /**
   * Profil "Ekran ekle" (§4.10): kare native bellekten doğrudan şifreli gönderilir, sunucuda not çıkarılır, hak düşmez.
   * [image] çağıran tarafından kapatılır; kare cihazda biriktirilmez.
   */
  suspend fun addProfileScreen(image: CapturedImage, profileToken: String?, language: String): ProfileScreenOutcome

  /** Notlardan 3 ilk DM; hak ekran kademesine göre düşer. Ekran gönderilmez. */
  suspend fun generateProfile(profileToken: String, otherPartyAge: Int?, language: String): AnalyzeOutcome

  /** 👍/👎 (ADR-049): yalnızca ton ve oy gider. Başarıysa true. */
  suspend fun feedback(suggestion: Suggestion, helpful: Boolean): Boolean = false

  /** "Bildir": yalnızca bildirilen öneri metni ve neden gider (sunucuda şifreli, kısa süreli). Başarıysa true. */
  suspend fun report(suggestion: Suggestion, text: String, reason: ReportReason): Boolean = false
}
