package ai.copcatan.overlay.source

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.SuggestionSource
import ai.copcatan.overlay.model.Tone
import android.content.Context
import kotlinx.coroutines.delay

/**
 * YALNIZCA debug derleme: anahtarlar (Anthropic, Google OAuth) gelene kadar paneli yerel örnek veriyle geliştirmek
 * için (ADR-030). Görüntü hiçbir yere gönderilmez; çağıran `use {}` ile hemen siler. Release derlemesinde bu dosya
 * yoktur (`src/release` karşılığı servis kullanılamıyor döner).
 */
object SuggestionSources {
  fun create(@Suppress("UNUSED_PARAMETER") context: Context): SuggestionSource = PreviewSuggestionSource()
}

private class PreviewSuggestionSource : SuggestionSource {
  private var round = 0

  override suspend fun analyze(image: CapturedImage, request: AnalyzeRequest): AnalyzeOutcome {
    delay(LATENCY_MS)
    round++
    val samples = if (request.language == "tr") TR else EN
    return AnalyzeOutcome.Success(
      suggestions = Tone.entries.mapIndexed { index, tone ->
        Suggestion("preview-$round-${tone.wire}", tone, samples[index])
      },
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
    return RefineOutcome.Success(
      suggestion = suggestion.copy(id = "preview-$round-${suggestion.tone.wire}", text = "$currentText (${action.wire})"),
      contextToken = "preview-context-$round",
      ceilingReached = false,
    )
  }

  companion object {
    private const val LATENCY_MS = 900L
    private val TR = listOf(
      "bu fotoğraftaki ışık çok iyi, nerede çekildi?",
      "o manzarayı tek başına mı keşfettin yoksa rehberin mi vardı",
      "böyle bir gün batımını paylaşacak birini arıyor gibisin 🙂",
    )
    private val EN = listOf(
      "the light in this one is great, where was it taken?",
      "did you find that view on your own or did someone show you",
      "looks like a sunset that needs company 🙂",
    )
  }
}
