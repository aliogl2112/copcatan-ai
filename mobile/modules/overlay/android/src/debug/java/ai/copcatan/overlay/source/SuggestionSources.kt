package ai.copcatan.overlay.source

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import ai.copcatan.overlay.session.OverlaySettings
import android.content.Context
import kotlinx.coroutines.delay

/**
 * YALNIZCA debug derleme: anahtarlar gelene kadar paneli yerel örnek veriyle geliştirmek için (ADR-030). Ekran
 * gerçekte analiz edilmez (panel bunu "önizleme" uyarısıyla söyler); görüntü hiçbir yere gönderilmez, çağıran
 * `use {}` ile hemen siler. Release derlemesinde bu dosya yoktur.
 */
object SuggestionSources {
  fun create(@Suppress("UNUSED_PARAMETER") context: Context): SuggestionSource = PreviewSuggestionSource()
}

private class PreviewSuggestionSource : SuggestionSource {
  override val isPreview: Boolean = true

  private var round = 0
  private val cursor = mutableMapOf<String, Int>()

  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
    delay(LATENCY_MS)
    round++
    return AnalyzeOutcome.Success(
      suggestions = listOf(Tone.DISTANT, Tone.BOLD, Tone.FLIRTY).map { tone -> Suggestion("preview-$round-${tone.wire}", tone, next(tone.wire, request.language)) },
      contextToken = "preview-context-$round",
      detectedMode = null,
    )
  }

  override suspend fun refine(
    contextToken: String,
    suggestion: Suggestion,
    currentText: String,
    action: RefineAction,
  ): RefineOutcome {
    delay(LATENCY_MS)
    round++
    // Gerçek uçta "daha X" kartı bir kademe kaydırır; önizlemede hedef tonun havuzundan sıradaki örnek gelir.
    val pool = when (action) {
      RefineAction.REGENERATE -> suggestion.tone.wire
      RefineAction.MORE_FLIRTY -> Tone.FLIRTY.wire
      RefineAction.MORE_BOLD -> Tone.BOLD.wire
      RefineAction.MORE_DISTANT -> Tone.DISTANT.wire
      RefineAction.MORE_FRIENDLY -> FRIENDLY
    }
    var text = next(pool, OverlaySettings.language.value)
    if (text == currentText) text = next(pool, OverlaySettings.language.value)
    return RefineOutcome.Success(
      suggestion = suggestion.copy(id = "preview-$round-${suggestion.tone.wire}", text = text),
      contextToken = "preview-context-$round",
      ceilingReached = false,
    )
  }

  private fun next(pool: String, language: String): String {
    val texts = (if (language == "tr") TR else EN).getValue(pool)
    val index = cursor.getOrDefault("$language/$pool", 0)
    cursor["$language/$pool"] = index + 1
    return texts[index % texts.size]
  }

  companion object {
    private const val LATENCY_MS = 900L
    private const val FRIENDLY = "friendly"
    private val TR = mapOf(
      "distant" to listOf(
        "bu fotoğraftaki ışık çok iyi, nerede çekildi?",
        "arka plandaki yer tanıdık geldi, orası neresi",
        "fotoğrafı sen mi çektin yoksa biri mi yardım etti",
      ),
      "bold" to listOf(
        "o manzarayı tek başına mı keşfettin yoksa rehberin mi vardı",
        "bahse girerim oraya ilk giden sen değilsin ama en iyi pozu sen vermişsin",
        "itiraf et, o fotoğraf için en az on deneme yaptın",
      ),
      "flirty" to listOf(
        "böyle bir gün batımını paylaşacak birini arıyor gibisin 🙂",
        "o manzara güzel ama kadrajdaki gülümseme daha çok dikkatimi çekti",
        "bir dahaki gün batımında rehberlik teklifim geçerli",
      ),
      FRIENDLY to listOf(
        "harika bir yer seçmişsin, oraya ben de gitmek istiyorum",
        "bu fotoğraf iyi bir hafta sonu hikâyesine benziyor, anlatsana",
      ),
    )
    private val EN = mapOf(
      "distant" to listOf(
        "the light in this one is great, where was it taken?",
        "that place in the back looks familiar, where is it",
        "did you take this one or did someone help",
      ),
      "bold" to listOf(
        "did you find that view on your own or did someone show you",
        "bet you weren't the first one there but you got the best shot",
        "be honest, how many tries did that photo take",
      ),
      "flirty" to listOf(
        "looks like a sunset that needs company 🙂",
        "the view is nice but the smile in the frame caught my eye more",
        "my offer to be your sunset guide next time still stands",
      ),
      FRIENDLY to listOf(
        "great spot, now i want to go there too",
        "this looks like a good weekend story, tell me",
      ),
    )
  }
}
