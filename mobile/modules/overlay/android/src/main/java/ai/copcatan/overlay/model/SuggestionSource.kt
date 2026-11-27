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
}
